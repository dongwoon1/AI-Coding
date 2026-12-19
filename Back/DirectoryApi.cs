using System.Text.Json;
using System.ComponentModel.DataAnnotations;
using Npgsql;
using System.Security.Claims;
using System.Text.RegularExpressions;

internal static class DirectoryApi
{
    private static readonly string[] Positions =
    [
        "Account Executive", "Buyer", "Chief Executive Officer", "Chief Financial Officer",
        "Chief Operating Officer", "Chief Technology Officer", "Customer Service Manager",
        "Design Engineer", "Director", "Financial Analyst", "General Manager", "HR Specialist",
        "Intern", "Logistics Coordinator", "Maintenance Technician", "Manager", "Planner",
        "Production Technician", "Quality Inspector", "Service Advisor", "Software Engineer",
        "Supervisor", "Systems Engineer", "Team Lead", "Vice President"
    ];
    private sealed record Catalog(string Table, string? Extra = null, bool AdminOnly = false);
    private static readonly Dictionary<string, Catalog> Catalogs = new()
    {
        ["partners"] = new("partners"),
        ["employees"] = new("employees", "department", true),
        ["departments"] = new("departments", null, true),
        ["items"] = new("items", "unit"),
        ["warehouses"] = new("warehouses")
    };

    internal record Entry(string? Code, string? Name, string? Extra, string? Version, Dictionary<string,string?>? Profile);

    private static readonly Dictionary<string, string[]> ProfileFields = new()
    {
        ["partners"] = ["contact","phone","email","address","type"],
        ["employees"] = ["phone","email","position"],
        ["departments"] = ["location"],
        ["warehouses"] = ["location","contact","phone"],
        ["items"] = ["grade","specification","threshold"]
    };

    private static bool ValidProfile(string kind, Dictionary<string,string?>? profile)
    {
        if (profile == null) return true;
        foreach (var (key, raw) in profile)
        {
            if (!ProfileFields[kind].Contains(key)) return false;
            var value = raw?.Trim();
            if (string.IsNullOrEmpty(value)) continue;
            if (value.Length>160 || value.Any(char.IsControl)) return false;
            if (key=="phone" && !Regex.IsMatch(value, @"\A[0-9+() -]{5,24}\z")) return false;
            if (key=="email" && !new EmailAddressAttribute().IsValid(value)) return false;
            if (key=="type" && value is not ("customer" or "supplier" or "both")) return false;
            if (key=="threshold" && !Regex.IsMatch(value, @"\A[0-9]{1,12}(\.[0-9]{1,3})?\z")) return false;
        }
        return true;
    }
    public static bool IsCode(string? value) =>
        value is not null && Regex.IsMatch(value, @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,31}\z");

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/employee-positions",()=>Positions).RequireAuthorization(p=>p.RequireRole("admin"));
        api.MapGet("/directory/{kind}", List);
        api.MapPost("/directory/{kind}", Save).RequireAuthorization(p => p.RequireRole("admin"));
        api.MapGet("/choices/{kind}", Choices);
        api.MapGet("/directory/{kind}/{code}/history", History).RequireAuthorization(p=>p.RequireRole("admin"));
    }

    private static async Task<IResult> History(string kind, string code, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!Catalogs.ContainsKey(kind) || !IsCode(code)) return Results.BadRequest();
        return await PortalDb.Rows(db, """
            SELECT revision,name,extra,editor,recorded,profile FROM directory_history
            WHERE kind=$1 AND code=$2 ORDER BY revision DESC LIMIT 30
            """,ct,kind,code);
    }

    private static Task<IResult> Choices(string kind, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!Catalogs.TryGetValue(kind, out var catalog))
            return Task.FromResult(Results.NotFound());
        if (catalog.AdminOnly && !user.IsInRole("admin")) return Task.FromResult(Results.Forbid());
        var filter = $"WHERE portal_visible('{catalog.Table}',code)" + (kind=="employees"?" AND department IS NOT NULL":"");
        return PortalDb.Rows(db, $"SELECT code,name FROM {catalog.Table} {filter} ORDER BY code", ct);
    }

    private static async Task<IResult> List(string kind, string? q, string? sort, bool? desc, int? page, int? size,  NpgsqlDataSource db,
        ClaimsPrincipal user, CancellationToken ct)
    {
        if (!ListPage.TryRead(page,size,user,out var limit,out var offset)) return Results.BadRequest();
        if (!Catalogs.TryGetValue(kind, out var catalog)) return Results.NotFound();
        if (catalog.AdminOnly && !user.IsInRole("admin"))
        {
            if (kind!="employees") return Results.Forbid();
            await using var hr=db.CreateCommand("SELECT department='D06' FROM pay_people WHERE code=$1");
            hr.Parameters.AddWithValue(user.FindFirstValue("employee")!);
            if (await hr.ExecuteScalarAsync(ct) is not true) return Results.Forbid();
        }
        if (q?.Length > 100 || page is < 1 or > 1000000) return Results.BadRequest();

        // All identifiers originate from the server-side catalog.
        var extra = catalog.Extra is null ? "NULL::text" : $"t.{catalog.Extra}";
        var join = kind == "employees" ? "JOIN departments d ON t.department=d.code" : "";
        var label = kind == "employees" ? "d.name" : extra;
        var order=sort switch
        {
            null or "code"=>"t.code",
            "name"=>"lower(t.name)",
            "department" when kind=="employees"=>"lower(d.name)",
            "position" when kind=="employees"=>"lower(h.profile->>'position')",
            _=>null
        };
        if(order==null) return Results.BadRequest();
        var direction=desc==true?"DESC":"ASC";
        var sql = $"""
            SELECT t.code,t.name,{extra} AS extra,{label} AS label,CASE WHEN $3='employees' THEN t.code||':'||t.xmin::text ELSE t.xmin::text END AS version,
                   h.profile,h.editor,h.recorded,count(*) OVER() AS total
            FROM {catalog.Table} t {join}
            LEFT JOIN LATERAL (SELECT profile,editor,recorded FROM directory_history
               WHERE kind=$3 AND code=t.code ORDER BY revision DESC LIMIT 1) h ON true
            WHERE portal_visible($3,t.code) AND strpos(lower(concat_ws(' ',t.code,t.name,{extra},{label},h.profile::text)),lower($1))>0
            ORDER BY {order} {direction} NULLS LAST,t.code LIMIT $4 OFFSET $2
            """;
        return await PortalDb.Rows(db, sql, ct, q?.Trim() ?? "", offset,kind,limit);
    }

    private static async Task<IResult> Save(string kind, Entry input, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!Catalogs.TryGetValue(kind, out var catalog)) return Results.NotFound();
        var code = input.Code?.Trim();
        if (kind=="employees")
        {
            if (code=="SYSADMIN" || input.Profile==null || !input.Profile.TryGetValue("position",out var position)
                || !Positions.Contains(position)) return Results.BadRequest();
            // An edit token identifies one employee even if a bulk import shared the same xmin.
            if (input.Version is string token)
            {
                var parts=token.Split(':');
                if (parts.Length!=2 || parts[0]!=code) return Results.BadRequest();
                input=input with { Version=parts[1] };
            }
        }
        var name = input.Name?.Trim();
        var extra = input.Extra?.Trim();
        if (!ValidProfile(kind,input.Profile) || !IsCode(code) || string.IsNullOrWhiteSpace(name) || name.Length > 100 || name.Any(char.IsControl) ||
            (catalog.Extra != null && (string.IsNullOrWhiteSpace(extra) || extra.Length > 32 || extra.Any(char.IsControl))) ||
            (input.Version != null && !uint.TryParse(input.Version, out _)))
            return Results.BadRequest();

        var column = catalog.Extra is null ? "" : $",{catalog.Extra}";
        var parameter = catalog.Extra is null ? "" : ",$3";
        var assign = catalog.Extra is null ? "" : $",{catalog.Extra}=$3";
        var version = catalog.Extra is null ? "$3" : "$4";
        var sql = input.Version == null
            ? $"INSERT INTO {catalog.Table}(code,name{column}) VALUES($1,$2{parameter})"
            : $"UPDATE {catalog.Table} SET name=$2{assign} WHERE code=$1 AND xmin::text={version} AND portal_visible('{catalog.Table}',code)";
        // Historical quantities keep their original unit.
        if (kind=="items" && input.Version!=null) sql+=" AND unit=$3";
        await using var conn=await db.OpenConnectionAsync(ct);
        await using var tx=await conn.BeginTransactionAsync(ct);
        await using var cmd=new NpgsqlCommand(sql,conn,tx);
        cmd.Parameters.AddWithValue(code!);
        cmd.Parameters.AddWithValue(name);
        if (catalog.Extra != null) cmd.Parameters.AddWithValue(extra!);
        if (input.Version != null) cmd.Parameters.AddWithValue(input.Version);
        if (await cmd.ExecuteNonQueryAsync(ct) != 1) return Results.Conflict();
        await using var snapshot=new NpgsqlCommand("""
            INSERT INTO directory_history(kind,code,name,extra,profile,editor)
            VALUES($1,$2,$3,$4,$5::jsonb,$6)
            """,conn,tx);
        snapshot.Parameters.AddWithValue(kind);
        snapshot.Parameters.AddWithValue(code!);
        snapshot.Parameters.AddWithValue(name);
        snapshot.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text,catalog.Extra==null ? DBNull.Value : extra!);
        var profile = input.Profile?.Where(p=>!string.IsNullOrWhiteSpace(p.Value))
            .ToDictionary(p=>p.Key,p=>p.Value!.Trim());
        snapshot.Parameters.AddWithValue(JsonSerializer.Serialize(profile ?? []));
        snapshot.Parameters.AddWithValue(user.FindFirstValue("employee")!);
        await snapshot.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return input.Version == null ? Results.Created($"/api/directory/{kind}", new { code }) : Results.NoContent();
    }
}
