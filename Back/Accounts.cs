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
                   c.login IS NOT NULL AS configured, EXISTS(SELECT FROM pending_password_changes p WHERE p.login=a.login) AS pending
            FROM accounts a JOIN employees e ON e.code=a.employee
            LEFT JOIN credentials c ON c.login=a.login WHERE portal_visible('accounts',a.login) ORDER BY a.login
            """, ct));
        admin.MapPost("", Create);
        admin.MapPut("/{login}/enabled", Toggle);
        admin.MapPut("/{login}/temporary", Temporary).RequireRateLimiting("password");
        admin.MapGet("/events",(NpgsqlDataSource db,CancellationToken ct)=>PortalDb.Rows(db,"""
            SELECT id,login,action,actor,occurred FROM account_events ORDER BY id DESC LIMIT 50
            """,ct));
    }

    internal record NewAccount(string? Login, string? Employee, string? Password);
    internal record AccountState(bool? Enabled);
    internal record Change(string? Current, string? Password);

    private static async Task<IResult> Create(NewAccount input, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Employee) || !Valid(input.Password) ||
            !System.Text.RegularExpressions.Regex.IsMatch(input.Login ?? "", @"\A[a-zA-Z0-9._-]{2,64}\z"))
            return Results.BadRequest();
        await using var cmd = db.CreateCommand("""
            WITH added AS (
                INSERT INTO accounts(login,employee,enabled) VALUES($1,$2,true) RETURNING login
            ), issued AS (
                INSERT INTO credentials(login,password_hash) SELECT login,$3 FROM added RETURNING login
            )
            INSERT INTO account_events(login,action,actor) SELECT login,'created',$4 FROM issued
            """);
        cmd.Parameters.AddWithValue(input.Login!);
        cmd.Parameters.AddWithValue(input.Employee);
        cmd.Parameters.AddWithValue(Hasher.HashPassword(input.Login!, input.Password!));
        cmd.Parameters.AddWithValue(user.Identity!.Name!);
        await cmd.ExecuteNonQueryAsync(ct);
        return Results.Created("/api/accounts", new { login = input.Login });
    }

    private static async Task<IResult> Toggle(string login, AccountState input, ClaimsPrincipal user,
        NpgsqlDataSource db, CancellationToken ct)
    {
        if (input.Enabled is null || login == user.Identity!.Name) return Results.BadRequest();
        await using var cmd = db.CreateCommand("""
            WITH changed AS (
              UPDATE accounts SET enabled=$2 WHERE portal_visible('accounts',login) AND portal_visible('employees',employee) AND login=$1
              AND EXISTS (SELECT FROM credentials WHERE login=$1 AND NOT is_admin)
              RETURNING login
            ), revoked AS (
              UPDATE credentials SET version=gen_random_uuid() FROM changed
              WHERE credentials.login=changed.login RETURNING credentials.login
            )
            INSERT INTO account_events(login,action,actor)
            SELECT login,CASE WHEN $2 THEN 'enabled' ELSE 'disabled' END,$3 FROM revoked
            """);
        cmd.Parameters.AddWithValue(login);
        cmd.Parameters.AddWithValue(input.Enabled.Value);
        cmd.Parameters.AddWithValue(user.Identity!.Name!);
        return await cmd.ExecuteNonQueryAsync(ct) == 1 ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> Temporary(string login, Change input, ClaimsPrincipal user,
        NpgsqlDataSource db, CancellationToken ct)
    {
        var admin=user.Identity!.Name!;
        if (login==admin || !Valid(input.Password) || !Valid(input.Current) || input.Current==input.Password)
            return Results.BadRequest();
        await using var verify=db.CreateCommand("SELECT password_hash FROM credentials WHERE login=$1 AND is_admin AND version=$2");
        verify.Parameters.AddWithValue(admin);
        verify.Parameters.AddWithValue(Guid.Parse(user.FindFirstValue("version")!));
        var hash=(string?)await verify.ExecuteScalarAsync(ct);
        if (hash==null || Hasher.VerifyHashedPassword(admin,hash,input.Current!)==PasswordVerificationResult.Failed)
            return Results.BadRequest();
        await using var cmd=db.CreateCommand("""
            WITH issued AS (
              INSERT INTO credentials(login,password_hash) SELECT login,$2 FROM accounts WHERE portal_visible('accounts',login) AND portal_visible('employees',employee) AND login=$1
              ON CONFLICT(login) DO UPDATE SET password_hash=excluded.password_hash, version=gen_random_uuid()
              WHERE NOT credentials.is_admin RETURNING login
            )
            INSERT INTO account_events(login,action,actor) SELECT login,'temporary',$3 FROM issued
            """);
        cmd.Parameters.AddWithValue(login);
        cmd.Parameters.AddWithValue(Hasher.HashPassword(login,input.Password!));
        cmd.Parameters.AddWithValue(admin);
        return await cmd.ExecuteNonQueryAsync(ct)==1?Results.NoContent():Results.NotFound();
    }

    internal static async Task<IResult> ChangePassword(Change input, HttpContext context, NpgsqlDataSource db,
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
            WITH changed AS (
                UPDATE credentials SET password_hash=$1, version=gen_random_uuid()
                WHERE login=$2 AND version=$3 RETURNING login
            )
            INSERT INTO account_events(login,action,actor) SELECT login,'changed',login FROM changed
            """);
        cmd.Parameters.AddWithValue(Hasher.HashPassword(login, input.Password!));
        cmd.Parameters.AddWithValue(login);
        cmd.Parameters.AddWithValue(Guid.Parse(context.User.FindFirstValue("version")!));
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) return Results.Conflict();
        await context.SignOutAsync();
        return Results.NoContent();
    }
}
