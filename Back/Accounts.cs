using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Npgsql;

internal static class Accounts
{
    private static readonly PasswordHasher<string> Hasher = new();
    private static bool Valid(string? password) =>
        password is { Length: >= 12 and <= 128 } && !string.IsNullOrWhiteSpace(password);

    public static void Map(RouteGroupBuilder api)
    {
        var admin = api.MapGroup("/accounts").RequireAuthorization(p => p.RequireRole("admin"));
        admin.MapGet("", (NpgsqlDataSource db, CancellationToken ct) => PortalDb.Rows(db, """
            SELECT a.login, a.employee, e.name, a.enabled, coalesce(c.is_admin,false) AS admin,
                   c.login IS NOT NULL AS configured
            FROM accounts a JOIN employees e ON e.code=a.employee
            LEFT JOIN credentials c ON c.login=a.login ORDER BY a.login
            """, ct));
        admin.MapPost("", Create);
        admin.MapPut("/{login}/enabled", Toggle);
        api.MapPut("/password", ChangePassword).RequireRateLimiting("signin");
    }

    internal record NewAccount(string? Login, string? Employee, string? Password);
    internal record AccountState(bool? Enabled);
    internal record Change(string? Current, string? Password);

    private static async Task<IResult> Create(NewAccount input, NpgsqlDataSource db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Employee) || !Valid(input.Password) ||
            !System.Text.RegularExpressions.Regex.IsMatch(input.Login ?? "", @"\A[a-zA-Z0-9._-]{2,64}\z"))
            return Results.BadRequest();
        await using var cmd = db.CreateCommand("""
            WITH added AS (
                INSERT INTO accounts(login,employee,enabled) VALUES($1,$2,true) RETURNING login
            )
            INSERT INTO credentials(login,password_hash) SELECT login,$3 FROM added
            """);
        cmd.Parameters.AddWithValue(input.Login!);
        cmd.Parameters.AddWithValue(input.Employee);
        cmd.Parameters.AddWithValue(Hasher.HashPassword(input.Login!, input.Password!));
        await cmd.ExecuteNonQueryAsync(ct);
        return Results.Created("/api/accounts", new { login = input.Login });
    }

    private static async Task<IResult> Toggle(string login, AccountState input, ClaimsPrincipal user,
        NpgsqlDataSource db, CancellationToken ct)
    {
        if (input.Enabled is null || login == user.Identity!.Name) return Results.BadRequest();
        await using var cmd = db.CreateCommand("""
            WITH changed AS (
              UPDATE accounts SET enabled=$2 WHERE login=$1
              AND EXISTS (SELECT FROM credentials WHERE login=$1 AND NOT is_admin)
              RETURNING login
            )
            UPDATE credentials SET version=gen_random_uuid() FROM changed
            WHERE credentials.login=changed.login
            """);
        cmd.Parameters.AddWithValue(login);
        cmd.Parameters.AddWithValue(input.Enabled.Value);
        return await cmd.ExecuteNonQueryAsync(ct) == 1 ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> ChangePassword(Change input, HttpContext context, NpgsqlDataSource db,
        CancellationToken ct)
    {
        if (!Valid(input.Password) || !Valid(input.Current) || input.Current == input.Password)
            return Results.BadRequest();
        var login = context.User.Identity!.Name!;
        await using var query = db.CreateCommand("SELECT password_hash FROM credentials WHERE login=$1");
        query.Parameters.AddWithValue(login);
        var hash = (string?)await query.ExecuteScalarAsync(ct);
        if (hash is null || Hasher.VerifyHashedPassword(login, hash, input.Current!) == PasswordVerificationResult.Failed)
            return Results.BadRequest();
        await using var cmd = db.CreateCommand("""
            UPDATE credentials SET password_hash=$1, version=gen_random_uuid()
            WHERE login=$2 AND version=$3
            """);
        cmd.Parameters.AddWithValue(Hasher.HashPassword(login, input.Password!));
        cmd.Parameters.AddWithValue(login);
        cmd.Parameters.AddWithValue(Guid.Parse(context.User.FindFirstValue("version")!));
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) return Results.Conflict();
        await context.SignOutAsync();
        return Results.NoContent();
    }
}
