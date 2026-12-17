using Npgsql;
using System.Security.Claims;

internal static class Stock
{
    internal record Movement(Guid Id, string? Warehouse, string? Item, decimal Delta, string? Reason,
        string? Order, int? Line, string? Job);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/inventory", (string? q, bool? low, int? page, NpgsqlDataSource db, CancellationToken ct) =>
            List(false, q, page, db, ct,low??false));
        api.MapGet("/movements", (string? q, int? page, NpgsqlDataSource db, CancellationToken ct) =>
            List(true, q, page, db, ct));
        api.MapPost("/movements", Post).RequireAuthorization(p => p.RequireRole("admin"));
    }

    private static async Task<IResult> List(bool history, string? q, int? page, NpgsqlDataSource db,
        CancellationToken ct, bool low=false)
    {
        if (q?.Length > 100 || page is < 1 or > 1000000) return Results.BadRequest();
        const string inventory = """
            SELECT s.warehouse,w.name AS location,s.item,i.name,i.unit,s.quantity,profile.threshold,count(*) OVER() AS total
            FROM inventory s JOIN warehouses w ON s.warehouse=w.code JOIN items i ON s.item=i.code
            LEFT JOIN LATERAL (
                SELECT (profile->>'threshold')::numeric AS threshold FROM directory_history
                WHERE kind='items' AND code=s.item ORDER BY revision DESC LIMIT 1
            ) profile ON true
            WHERE strpos(lower(concat_ws(' ',w.name,w.code,i.name,i.code)),lower($1))>0
              AND (NOT $3 OR s.quantity<=profile.threshold)
            ORDER BY s.warehouse,s.item LIMIT 15 OFFSET $2
            """;
        const string movements = """
            SELECT s.id,s.posted_at AS posted,s.warehouse,w.name AS location,s.item,i.name,i.unit,
              s.delta,s.balance,s.reason,s.employee,q.heat,s.order_code AS reference,s.line_no AS line,s.job,
              count(*) OVER() AS total
            FROM stock_movements s JOIN warehouses w ON s.warehouse=w.code JOIN items i ON s.item=i.code
            LEFT JOIN LATERAL (SELECT heat FROM inspections WHERE job=s.job ORDER BY id DESC LIMIT 1) q ON true
            WHERE strpos(lower(concat_ws(' ',w.name,w.code,i.name,i.code,s.reason,s.order_code,s.job,q.heat)),lower($1))>0
            ORDER BY s.posted_at DESC,s.id LIMIT 15 OFFSET $2
            """;
        var offset=((page??1)-1)*15;
        return history ? await PortalDb.Rows(db,movements,ct,q?.Trim()??"",offset)
            : await PortalDb.Rows(db,inventory,ct,q?.Trim()??"",offset,low);
    }

    // Serialize competing receipts/shipments for one line without granting UPDATE on orders.
    internal static async Task LockLine(NpgsqlConnection conn, NpgsqlTransaction tx, string code, int line, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext($1),$2)", conn, tx);
        cmd.Parameters.AddWithValue(code);
        cmd.Parameters.AddWithValue(line);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<IResult> Post(Movement input, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || !DirectoryApi.IsCode(input.Item) || !DirectoryApi.IsCode(input.Warehouse)
            || !Orders.Quantity(Math.Abs(input.Delta)) || string.IsNullOrWhiteSpace(input.Reason)
            || input.Reason.Length > 160 || input.Reason.Any(char.IsControl)
            || (input.Order is null) != (input.Line is null) || input.Line is <= 0
            || (input.Order != null && !DirectoryApi.IsCode(input.Order))
            || (input.Job != null && (input.Order != null || !DirectoryApi.IsCode(input.Job))))
            return Results.BadRequest();

        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (input.Order != null)
        {
            await LockLine(conn, tx, input.Order, input.Line!.Value, ct);
            await using var check = new NpgsqlCommand("""
                SELECT 1 FROM orders o JOIN order_lines l ON l.order_code=o.code
                WHERE o.code=$1 AND l.line_no=$2 AND l.item=$3 AND (o.kind='purchase')=($4>0)
                AND l.quantity>=abs($4)+coalesce((SELECT sum(abs(delta)) FROM stock_movements
                  WHERE order_code=$1 AND line_no=$2),0)
                """,conn,tx);
            check.Parameters.AddWithValue(input.Order);
            check.Parameters.AddWithValue(input.Line.Value);
            check.Parameters.AddWithValue(input.Item!);
            check.Parameters.AddWithValue(input.Delta);
            if (await check.ExecuteScalarAsync(ct) is null) return Results.Conflict();
        }
        if (input.Job != null)
        {
            await Quality.LockJob(conn,tx,input.Job,ct);
            await using var verdict=new NpgsqlCommand("SELECT verdict FROM inspections WHERE job=$1 ORDER BY id DESC LIMIT 1",conn,tx);
            verdict.Parameters.AddWithValue(input.Job);
            if (await verdict.ExecuteScalarAsync(ct) is "hold") return Results.Conflict();
            await using var check = new NpgsqlCommand("""
                SELECT 1 FROM production_jobs WHERE code=$1 AND product=$2 AND quantity=$3
                """,conn,tx);
            check.Parameters.AddWithValue(input.Job);
            check.Parameters.AddWithValue(input.Item!);
            check.Parameters.AddWithValue(input.Delta);
            if (await check.ExecuteScalarAsync(ct) is null) return Results.BadRequest();
        }
        var sql = input.Delta > 0 ? """
            INSERT INTO inventory(warehouse,item,quantity) VALUES($1,$2,$3)
            ON CONFLICT(warehouse,item) DO UPDATE SET quantity=inventory.quantity+excluded.quantity
            RETURNING quantity
            """ : """
            UPDATE inventory SET quantity=quantity+$3 WHERE warehouse=$1 AND item=$2 AND quantity>=-$3
            RETURNING quantity
            """;
        await using var adjust = new NpgsqlCommand(sql,conn,tx);
        adjust.Parameters.AddWithValue(input.Warehouse!);
        adjust.Parameters.AddWithValue(input.Item!);
        adjust.Parameters.AddWithValue(input.Delta);
        if (await adjust.ExecuteScalarAsync(ct) is not decimal balance) return Results.Conflict();

        await using var log = new NpgsqlCommand("""
            INSERT INTO stock_movements(id,warehouse,item,delta,balance,reason,employee,order_code,line_no,job)
            VALUES($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)
            """,conn,tx);
        log.Parameters.AddWithValue(input.Id);
        log.Parameters.AddWithValue(input.Warehouse!);
        log.Parameters.AddWithValue(input.Item!);
        log.Parameters.AddWithValue(input.Delta);
        log.Parameters.AddWithValue(balance);
        log.Parameters.AddWithValue(input.Reason.Trim());
        log.Parameters.AddWithValue(user.FindFirstValue("employee")!);
        log.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text,(object?)input.Order ?? DBNull.Value);
        log.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Integer,(object?)input.Line ?? DBNull.Value);
        log.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text,(object?)input.Job ?? DBNull.Value);
        await log.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new {input.Id, balance});
    }
}
