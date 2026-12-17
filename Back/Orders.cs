using System.Security.Claims;
using Npgsql;

internal static class Orders
{
    internal record Line(string? Item, decimal Quantity, decimal UnitPrice);
    internal record NewOrder(string? Code, string? Kind, string? Partner, DateOnly? Date, Line?[]? Lines);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/orders", List);
        api.MapGet("/orders/{code}", Details);
        api.MapPost("/orders", Create).RequireAuthorization(p=>p.RequireRole("admin"));
    }

    private static async Task<IResult> List(string kind, string? partner, string? status, string? q, int? page, DateOnly? from, DateOnly? to,
        NpgsqlDataSource db, CancellationToken ct)
    {
        if ((!string.IsNullOrEmpty(partner) && !DirectoryApi.IsCode(partner)) || status is not (null or "all" or "open" or "done") || kind is not ("sale" or "purchase") || q?.Length > 100 ||
            page is < 1 or > 1000000 || from > to) return Results.BadRequest();
        return await PortalDb.Rows(db, """
            SELECT o.code,o.kind,o.ordered_on AS date,p.name AS partner,e.name AS owner,
                count(*) AS lines,sum(l.quantity*l.unit_price) AS amount,
                bool_and(l.quantity=coalesce(m.moved,0)) AS done,count(*) OVER() AS total
            FROM orders o JOIN partners p ON p.code=o.partner JOIN employees e ON e.code=o.owner_code
            JOIN order_lines l ON l.order_code=o.code
            LEFT JOIN (SELECT order_code,line_no,sum(abs(delta)) AS moved FROM stock_movements
                WHERE order_code IS NOT NULL GROUP BY order_code,line_no) m
                ON m.order_code=l.order_code AND m.line_no=l.line_no
            WHERE o.kind=$1 AND strpos(lower(concat_ws(' ',o.code,p.name,e.name)),lower($2))>0
              AND ($7='' OR o.partner=$7) AND o.ordered_on BETWEEN $3 AND $4
            GROUP BY o.code,p.name,e.name
            HAVING $6='all' OR bool_and(l.quantity=coalesce(m.moved,0))=($6='done')
            ORDER BY o.ordered_on DESC,o.code DESC LIMIT 15 OFFSET $5
            """, ct, kind, q?.Trim() ?? "", from ?? new DateOnly(1,1,2),
            to ?? new DateOnly(9999,12,31), ((page??1)-1)*15, status??"all",partner??"");
    }

    private static async Task<IResult> Details(string code, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!DirectoryApi.IsCode(code)) return Results.BadRequest();
        return await PortalDb.Rows(db, """
            SELECT l.line_no AS line,l.item,i.name,i.unit,l.quantity,l.unit_price AS price,
                l.quantity*l.unit_price AS amount,
                l.quantity-coalesce((SELECT sum(abs(delta)) FROM stock_movements m
                    WHERE m.order_code=l.order_code AND m.line_no=l.line_no),0) AS remaining,
                l.quantity-coalesce((SELECT sum(quantity) FROM production_jobs j
                    WHERE j.order_code=l.order_code AND j.line_no=l.line_no),0) AS unplanned
            FROM order_lines l JOIN items i ON i.code=l.item WHERE l.order_code=$1 ORDER BY l.line_no
            """, ct, code);
    }

    public static bool Quantity(decimal n) => n > 0 && n < 1_000_000_000_000m && decimal.Round(n,3)==n;
    private static async Task<IResult> Create(NewOrder input, ClaimsPrincipal user,
        NpgsqlDataSource db, CancellationToken ct)
    {
        if (!DirectoryApi.IsCode(input.Code) || !DirectoryApi.IsCode(input.Partner) ||
            input.Kind is not ("sale" or "purchase") || input.Date is null ||
            input.Date.Value.Year is < 1900 or > 9998 || input.Lines is not { Length: >= 1 and <= 100 } ||
            input.Lines.Any(l=>l is null || !DirectoryApi.IsCode(l.Item) || !Quantity(l.Quantity) ||
                l.UnitPrice is < 0 or >= 10_000_000_000_000m || decimal.Round(l.UnitPrice,2)!=l.UnitPrice))
            return Results.BadRequest();

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using var header = new NpgsqlCommand("""
            INSERT INTO orders(code,kind,partner,ordered_on,owner_code) VALUES($1,$2,$3,$4,$5)
            """,conn,tx);
        header.Parameters.AddWithValue(input.Code!);
        header.Parameters.AddWithValue(input.Kind);
        header.Parameters.AddWithValue(input.Partner!);
        header.Parameters.AddWithValue(input.Date.Value);
        header.Parameters.AddWithValue(user.FindFirstValue("employee")!);
        await header.ExecuteNonQueryAsync(ct);

        await using var lines = new NpgsqlCommand("""
            INSERT INTO order_lines(order_code,line_no,item,quantity,unit_price)
            SELECT $1, seq, item, qty, price FROM unnest($2::text[],$3::numeric[],$4::numeric[])
            WITH ORDINALITY AS details(item,qty,price,seq)
            """,conn,tx);
        lines.Parameters.AddWithValue(input.Code!);
        lines.Parameters.AddWithValue(input.Lines.Select(l=>l!.Item!).ToArray());
        lines.Parameters.AddWithValue(input.Lines.Select(l=>l!.Quantity).ToArray());
        lines.Parameters.AddWithValue(input.Lines.Select(l=>l!.UnitPrice).ToArray());
        await lines.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Created("/api/orders/"+input.Code, new {input.Code});
    }
}
