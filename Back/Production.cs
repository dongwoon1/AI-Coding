using System.Security.Claims;
using Npgsql;

internal static class Production
{
    internal record Job(string? Code, string? Product, decimal Quantity, DateOnly? Due, string? Order, int? Line);
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/production", List);
        api.MapPost("/production", Create).RequireAuthorization(p=>p.RequireRole("admin"));
    }
    private static async Task<IResult> List(string? q, string? status, int? page, int? size, ClaimsPrincipal user,  NpgsqlDataSource db, CancellationToken ct)
    {
        if (!ListPage.TryRead(page,size,user,out var limit,out var offset)) return Results.BadRequest();
        if (q?.Length > 100 || page is < 1 or > 1000000 || status is not (null or "all" or "open" or "done" or "late" or "hold"))
            return Results.BadRequest();
        return await PortalDb.Rows(db, """
            SELECT j.code,j.order_code AS reference,j.line_no AS line,j.product,i.name,i.unit,
                j.quantity,j.due_on AS due,m.posted_at AS completed,m.warehouse,v.heat,v.verdict,count(*) OVER() AS total
            FROM production_jobs j JOIN items i ON i.code=j.product LEFT JOIN stock_movements m ON m.job=j.code
            LEFT JOIN LATERAL (SELECT heat,verdict FROM inspections WHERE job=j.code ORDER BY id DESC LIMIT 1) v ON true
            WHERE portal_visible('production',j.code) AND strpos(lower(concat_ws(' ',j.code,j.order_code,j.product,i.name,v.heat)),lower($1))>0
              AND ($2='all' OR ($2='hold' AND v.verdict='hold') OR (m.id IS NOT NULL AND $2='done') OR (m.id IS NULL AND
                  ($2='open' OR ($2='late' AND j.due_on<(now() AT TIME ZONE 'Asia/Tokyo')::date))))
            ORDER BY m.id IS NOT NULL,j.due_on,j.code LIMIT $4 OFFSET $3
            """,ct,q?.Trim()??"",status??"all",offset,limit);
    }

    private static async Task<IResult> Create(Job input, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!DirectoryApi.IsCode(input.Code) || !DirectoryApi.IsCode(input.Product) ||
            !Orders.Quantity(input.Quantity) || input.Due is null || input.Due.Value.Year is < 1900 or > 9998 ||
            (input.Order is null)!=(input.Line is null) || input.Line is <= 0 ||
            (input.Order!=null && !DirectoryApi.IsCode(input.Order))) return Results.BadRequest();

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (input.Order != null && input.Line is int line)
        {
            await Orders.LockOrder(conn,tx,input.Order,ct);
            await using var check = new NpgsqlCommand("""
                SELECT 1 FROM order_lines l JOIN orders o ON o.code=l.order_code
                WHERE portal_visible('orders',o.code) AND NOT EXISTS(SELECT FROM order_cancellations WHERE order_code=o.code)
                  AND l.order_code=$1 AND l.line_no=$2 AND l.item=$3 AND o.kind='sale' AND o.ordered_on<=$4
                  AND l.quantity>=$5+coalesce((SELECT sum(quantity) FROM production_jobs
                      WHERE portal_visible('production',code) AND order_code=$1 AND line_no=$2),0)
                """,conn,tx);
            check.Parameters.AddWithValue(input.Order);
            check.Parameters.AddWithValue(line);
            check.Parameters.AddWithValue(input.Product!);
            check.Parameters.AddWithValue(input.Due.Value);
            check.Parameters.AddWithValue(input.Quantity);
            if (await check.ExecuteScalarAsync(ct) is null) return Results.Conflict();
        }
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO production_jobs(code,product,quantity,due_on,order_code,line_no)
            VALUES($1,$2,$3,$4,$5,$6)
            """,conn,tx);
        cmd.Parameters.AddWithValue(input.Code!);
        cmd.Parameters.AddWithValue(input.Product!);
        cmd.Parameters.AddWithValue(input.Quantity);
        cmd.Parameters.AddWithValue(input.Due.Value);
        cmd.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text,(object?)input.Order??DBNull.Value);
        cmd.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Integer,(object?)input.Line??DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Created("/api/production",new { input.Code });
    }
}
