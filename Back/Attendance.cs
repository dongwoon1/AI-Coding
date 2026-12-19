using Npgsql;
using System.Security.Claims;
using System.Globalization;

internal static class Attendance
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/attendance", History);
        api.MapGet("/attendance/current", (ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct) =>
            PortalDb.Rows(db, """
                SELECT started_at AS started FROM attendance WHERE employee=$1 AND ended_at IS NULL
                """,ct,user.FindFirstValue("employee")!));
        api.MapPost("/attendance/start", (ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct) =>
            Punch(true, user, db, ct));
        api.MapPost("/attendance/end", (ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct) =>
            Punch(false, user, db, ct));
    }

    private static async Task<IResult> Punch(bool start, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        if (user.FindFirstValue("employee")=="SYSADMIN") return Results.Forbid();
        // Wall clock and employee identity always originate on the server.
        var sql = start ? """
            INSERT INTO attendance(employee,started_at) VALUES($1,clock_timestamp())
            ON CONFLICT DO NOTHING RETURNING started_at
            """ : """
            UPDATE attendance SET ended_at=clock_timestamp()
            WHERE employee=$1 AND ended_at IS NULL AND started_at<clock_timestamp() RETURNING ended_at
            """;
        await using var cmd=db.CreateCommand(sql);
        cmd.Parameters.AddWithValue(user.FindFirstValue("employee")!);
        if (await cmd.ExecuteScalarAsync(ct) is not DateTime stamp) return Results.Conflict();
        return Results.Ok(new { stamp });
    }

    private static async Task<IResult> History(string month, string? employee, ClaimsPrincipal user,
        NpgsqlDataSource db, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(month+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,
            DateTimeStyles.None,out var first) || first.Year is < 1900 or > 9998) return Results.BadRequest();
        var own = user.FindFirstValue("employee")!;
        if (string.IsNullOrWhiteSpace(employee)) employee=own=="SYSADMIN" && user.IsInRole("admin") ? "":own;
        if (employee!=own && !user.IsInRole("admin")) return Results.Forbid();
        if (employee.Length!=0 && !DirectoryApi.IsCode(employee)) return Results.BadRequest();
        return await PortalDb.Rows(db, """
            SELECT employee,e.name,employee||':'||extract(epoch FROM started_at)::text AS key,started_at AS started,ended_at AS ended,
              floor(extract(epoch FROM (ended_at-started_at)))::bigint AS seconds
            FROM attendance JOIN employees e ON employee=e.code
            WHERE portal_visible('attendance',employee||':'||extract(epoch FROM started_at)::text) AND ($1='' OR employee=$1) AND started_at>=($2::date::timestamp AT TIME ZONE 'Asia/Tokyo')
             AND started_at<(($2::date+interval '1 month') AT TIME ZONE 'Asia/Tokyo')
            ORDER BY started_at DESC,employee
            """,ct,employee,first);
    }
}
