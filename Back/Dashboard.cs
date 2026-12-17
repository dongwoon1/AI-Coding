using Npgsql;
using System.Security.Claims;

internal static class Dashboard
{
    internal record Announcement(string? Title, string? Body);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/dashboard", (NpgsqlDataSource db, CancellationToken ct) => PortalDb.Rows(db, """
            WITH remaining AS (
                SELECT DISTINCT o.kind,o.code FROM orders o JOIN order_lines l ON o.code=l.order_code
                LEFT JOIN (SELECT order_code,line_no,sum(abs(delta)) AS moved FROM stock_movements
                    WHERE order_code IS NOT NULL GROUP BY order_code,line_no) m
                    ON m.order_code=l.order_code AND m.line_no=l.line_no
                WHERE l.quantity>coalesce(m.moved,0)
                  AND NOT EXISTS(SELECT FROM order_cancellations WHERE order_code=o.code)
            ), jobs AS (
                SELECT due_on FROM production_jobs j
                WHERE NOT EXISTS(SELECT FROM stock_movements m WHERE m.job=j.code)
            )
            SELECT count(*) FILTER(WHERE kind='sale') AS sales,
                count(*) FILTER(WHERE kind='purchase') AS purchases,
                (SELECT count(*) FROM jobs) AS jobs,
                (SELECT count(*) FROM jobs WHERE due_on<(now() AT TIME ZONE 'Asia/Tokyo')::date) AS late
            FROM remaining
            """,ct));
        api.MapGet("/announcements", List);
        api.MapPost("/announcements", Publish).RequireAuthorization(p => p.RequireRole("admin"));
    }

    private static async Task<IResult> List(int? page, NpgsqlDataSource db, CancellationToken ct)
    {
        if (page is < 1 or > 1000000) return Results.BadRequest();
        return await PortalDb.Rows(db, """
            SELECT a.code,a.title,a.body,e.name AS author,t.published,count(*) OVER() AS total
            FROM announcements a JOIN employees e ON a.author=e.code
            LEFT JOIN announcement_times t ON t.code=a.code
            ORDER BY t.published DESC NULLS LAST,a.code DESC LIMIT 5 OFFSET $1
            """,ct,((page??1)-1)*5);
    }

    private static async Task<IResult> Publish(Announcement input, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Title) || input.Title.Length>100 || input.Title.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(input.Body) || input.Body.Length>4000 || input.Body.Contains('\0'))
            return Results.BadRequest();
        await using var cmd=db.CreateCommand("""
            WITH published AS (
                INSERT INTO announcements(code,title,body,author) VALUES(gen_random_uuid()::text,$1,$2,$3)
                RETURNING code
            )
            INSERT INTO announcement_times(code) SELECT code FROM published RETURNING code
            """);
        cmd.Parameters.AddWithValue(input.Title.Trim());
        cmd.Parameters.AddWithValue(input.Body.Trim());
        cmd.Parameters.AddWithValue(user.FindFirstValue("employee")!);
        return Results.Created("/api/announcements", new { code=await cmd.ExecuteScalarAsync(ct) });
    }
}
