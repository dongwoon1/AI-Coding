using Npgsql;
using System.Security.Claims;
using System.Text.RegularExpressions;

internal static class DirectoryApi
{
    private sealed record Catalog(string Table, string? Extra = null, bool AdminOnly = false);
    private static readonly Dictionary<string, Catalog> Catalogs = new()
    {
        ["partners"] = new("partners"),
        ["employees"] = new("employees", "department", true),
        ["departments"] = new("departments", null, true),
        ["items"] = new("items", "unit"),
        ["warehouses"] = new("warehouses")
    };

    internal record Entry(string? Code, string? Name, string? Extra, string? Version);
    public static bool IsCode(string? value) =>
        value is not null && Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,31}\z");

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/directory/{kind}", List);
        api.MapPost("/directory/{kind}", Save).RequireAuthorization(p => p.RequireRole("admin"));
        api.MapGet("/choices/{kind}", Choices);
    }

    private static Task<IResult> Choices(string kind, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!Catalogs.TryGetValue(kind, out var catalog))
            return Task.FromResult(Results.NotFound());
        if (catalog.AdminOnly && !user.IsInRole("admin")) return Task.FromResult(Results.Forbid());
        return PortalDb.Rows(db, $"SELECT code,name FROM {catalog.Table} ORDER BY code", ct);
    }

    private static async Task<IResult> List(string kind, string? q, int? page, NpgsqlDataSource db,
        ClaimsPrincipal user, CancellationToken ct)
    {
        if (!Catalogs.TryGetValue(kind, out var catalog)) return Results.NotFound();
        if (catalog.AdminOnly && !user.IsInRole("admin")) return Results.Forbid();
        if (q?.Length > 100 || page is < 1 or > 1000000) return Results.BadRequest();

        // All identifiers originate from the server-side catalog.
        var extra = catalog.Extra is null ? "NULL::text" : $"t.{catalog.Extra}";
        var join = kind == "employees" ? "JOIN departments d ON t.department=d.code" : "";
        var label = kind == "employees" ? "d.name" : extra;
        var sql = $"""
            SELECT t.code,t.name,{extra} AS extra,{label} AS label,t.xmin::text AS version,
                   count(*) OVER() AS total
            FROM {catalog.Table} t {join}
            WHERE strpos(lower(concat_ws(' ',t.code,t.name,{extra},{label})),lower($1))>0
            ORDER BY t.code LIMIT 15 OFFSET $2
            """;
        return await PortalDb.Rows(db, sql, ct, q?.Trim() ?? "", ((page ?? 1)-1)*15);
    }

    private static async Task<IResult> Save(string kind, Entry input, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!Catalogs.TryGetValue(kind, out var catalog)) return Results.NotFound();
        var code = input.Code?.Trim();
        var name = input.Name?.Trim();
        var extra = input.Extra?.Trim();
        if (!IsCode(code) || string.IsNullOrWhiteSpace(name) || name.Length > 100 || name.Any(char.IsControl) ||
            (catalog.Extra != null && (string.IsNullOrWhiteSpace(extra) || extra.Length > 32 || extra.Any(char.IsControl))) ||
            (input.Version != null && !uint.TryParse(input.Version, out _)))
            return Results.BadRequest();

        var column = catalog.Extra is null ? "" : $",{catalog.Extra}";
        var parameter = catalog.Extra is null ? "" : ",$3";
        var assign = catalog.Extra is null ? "" : $",{catalog.Extra}=$3";
        var version = catalog.Extra is null ? "$3" : "$4";
        var sql = input.Version == null
            ? $"INSERT INTO {catalog.Table}(code,name{column}) VALUES($1,$2{parameter})"
            : $"UPDATE {catalog.Table} SET name=$2{assign} WHERE code=$1 AND xmin::text={version}";
        await using var cmd = db.CreateCommand(sql);
        cmd.Parameters.AddWithValue(code!);
        cmd.Parameters.AddWithValue(name);
        if (catalog.Extra != null) cmd.Parameters.AddWithValue(extra!);
        if (input.Version != null) cmd.Parameters.AddWithValue(input.Version);
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) return Results.Conflict();
        return input.Version == null ? Results.Created($"/api/directory/{kind}", new { code }) : Results.NoContent();
    }
}
