using Npgsql;
using System.Security.Claims;

internal static class Stock
{
    internal record Movement(Guid Id, string? Warehouse, string? Item, decimal Delta, string? Reason,
        string? Order, int? Line, string? Job, string? Destination, string? MaterialFor);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/inventory", (string? q, bool? low, int? page, int? size, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct) =>
            List(false, q, page, size, user, db, ct,low??false));
        api.MapGet("/movements", (string? q, int? page, int? size, ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct) =>
            List(true, q, page, size, user, db, ct));
        api.MapPost("/movements", Post).RequireAuthorization(p => p.RequireRole("admin"));
    }

    private static async Task<IResult> List(bool history, string? q, int? page, int? size, ClaimsPrincipal user,  NpgsqlDataSource db,
        CancellationToken ct, bool low=false)
    {
        if (!ListPage.TryRead(page,size,user,out var limit,out var offset)) return Results.BadRequest();
        if (q?.Length > 100 || page is < 1 or > 1000000) return Results.BadRequest();
        const string inventory = """
            SELECT s.warehouse,w.name AS location,s.item,i.name,i.unit,s.quantity,profile.threshold,count(*) OVER() AS total
            FROM inventory s JOIN warehouses w ON s.warehouse=w.code JOIN items i ON s.item=i.code
            LEFT JOIN LATERAL (
                SELECT (profile->>'threshold')::numeric AS threshold FROM directory_history
                WHERE kind='items' AND code=s.item ORDER BY revision DESC LIMIT 1
            ) profile ON true
            WHERE portal_visible('warehouses',s.warehouse) AND portal_visible('items',s.item) AND strpos(lower(concat_ws(' ',w.name,w.code,i.name,i.code)),lower($1))>0
              AND (NOT $3 OR s.quantity<=profile.threshold)
            ORDER BY s.warehouse,s.item LIMIT $4 OFFSET $2
            """;
        const string movements = """
            SELECT s.id,s.posted_at AS posted,s.warehouse,w.name AS location,s.item,i.name,i.unit,
              s.delta,s.balance,s.reason,s.employee,q.heat,s.order_code AS reference,s.line_no AS line,s.job,pm.job AS material,peer.warehouse AS counterpart,
              count(*) OVER() AS total
            FROM stock_movements s JOIN warehouses w ON s.warehouse=w.code JOIN items i ON s.item=i.code
            LEFT JOIN production_materials pm ON pm.movement=s.id
            LEFT JOIN warehouse_transfers wt ON s.id=wt.issued OR s.id=wt.received
            LEFT JOIN stock_movements peer ON peer.id=CASE WHEN s.id=wt.issued THEN wt.received ELSE wt.issued END
            LEFT JOIN LATERAL (SELECT heat FROM inspections WHERE job=coalesce(s.job,pm.job) ORDER BY id DESC LIMIT 1) q ON true
            WHERE strpos(lower(concat_ws(' ',w.name,w.code,i.name,i.code,s.reason,s.order_code,s.job,q.heat,pm.job,peer.warehouse)),lower($1))>0
            ORDER BY s.posted_at DESC,s.id LIMIT $3 OFFSET $2
            """;

        return history ? await PortalDb.Rows(db,movements,ct,q?.Trim()??"",offset,limit)
            : await PortalDb.Rows(db,inventory,ct,q?.Trim()??"",offset,low,limit);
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

        if (new[]{input.Job,input.Order,input.Destination,input.MaterialFor}.Count(x=>x!=null)>1 ||
            (input.Destination!=null && (!DirectoryApi.IsCode(input.Destination) ||
                input.Destination==input.Warehouse || input.Delta>=0)) ||
            (input.MaterialFor!=null && (!DirectoryApi.IsCode(input.MaterialFor) || input.Delta>=0)))
            return Results.BadRequest();
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);
        if (input.Order != null && input.Line is int line)
        {
            await Orders.LockOrder(conn,tx,input.Order,ct);
            await using var check = new NpgsqlCommand("""
                SELECT 1 FROM orders o JOIN order_lines l ON l.order_code=o.code
                WHERE portal_visible('orders',o.code) AND o.code=$1 AND NOT EXISTS(SELECT FROM order_cancellations WHERE order_code=o.code)
                  AND l.line_no=$2 AND l.item=$3 AND (o.kind='purchase')=($4>0)
                AND l.quantity>=abs($4)+coalesce((SELECT sum(abs(delta)) FROM stock_movements
                  WHERE order_code=$1 AND line_no=$2),0)
                """,conn,tx);
            check.Parameters.AddWithValue(input.Order);
            check.Parameters.AddWithValue(line);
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
                SELECT 1 FROM production_jobs WHERE portal_visible('production',code) AND code=$1 AND product=$2 AND quantity=$3
                """,conn,tx);
            check.Parameters.AddWithValue(input.Job);
            check.Parameters.AddWithValue(input.Item!);
            check.Parameters.AddWithValue(input.Delta);
            if (await check.ExecuteScalarAsync(ct) is null) return Results.BadRequest();
        }
        if (input.MaterialFor != null)
        {
            await Quality.LockJob(conn,tx,input.MaterialFor,ct);
            await using var job=new NpgsqlCommand("""
                SELECT 1 FROM production_jobs j WHERE portal_visible('production',j.code) AND j.code=$1
                 AND NOT EXISTS (SELECT FROM stock_movements WHERE job=j.code)
                """,conn,tx);
            job.Parameters.AddWithValue(input.MaterialFor);
            if(await job.ExecuteScalarAsync(ct) is null) return Results.Conflict();
        }
        if (input.Destination!=null)
        {
            // Serialize opposite transfers of the same item before acquiring inventory row locks.
            await using var gate=new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext($1),-3)",conn,tx);
            gate.Parameters.AddWithValue(input.Item!);
            await gate.ExecuteNonQueryAsync(ct);
        }
        var employee=user.FindFirstValue("employee")!;
        var balance=await Record(conn,tx,input,employee,ct);
        if (balance is null) return Results.Conflict();
        if (input.Destination!=null)
        {
            var inbound=input with {Id=Guid.NewGuid(), Warehouse=input.Destination, Delta=-input.Delta, Destination=null};
            if (await Record(conn,tx,inbound,employee,ct) is null) return Results.Conflict();
            await using var link=new NpgsqlCommand("INSERT INTO warehouse_transfers(issued,received) VALUES($1,$2)",conn,tx);
            link.Parameters.AddWithValue(input.Id);
            link.Parameters.AddWithValue(inbound.Id);
            await link.ExecuteNonQueryAsync(ct);
        }
        if(input.MaterialFor!=null)
        {
            await using var link=new NpgsqlCommand("INSERT INTO production_materials(movement,job) VALUES($1,$2)",conn,tx);
            link.Parameters.AddWithValue(input.Id);
            link.Parameters.AddWithValue(input.MaterialFor);
            await link.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return Results.Ok(new {input.Id, balance});
    }

    private static async Task<decimal?> Record(NpgsqlConnection conn,NpgsqlTransaction tx,Movement input,
        string employee,CancellationToken ct)
    {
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
        if (await adjust.ExecuteScalarAsync(ct) is not decimal balance) return null;

        await using var log = new NpgsqlCommand("""
            INSERT INTO stock_movements(id,warehouse,item,delta,balance,reason,employee,order_code,line_no,job)
            VALUES($1,$2,$3,$4,$5,$6,$7,$8,$9,$10)
            """,conn,tx);
        log.Parameters.AddWithValue(input.Id);
        log.Parameters.AddWithValue(input.Warehouse!);
        log.Parameters.AddWithValue(input.Item!);
        log.Parameters.AddWithValue(input.Delta);
        log.Parameters.AddWithValue(balance);
        log.Parameters.AddWithValue(input.Reason!.Trim());
        log.Parameters.AddWithValue(employee);
        log.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text,(object?)input.Order ?? DBNull.Value);
        log.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Integer,(object?)input.Line ?? DBNull.Value);
        log.Parameters.AddWithValue(NpgsqlTypes.NpgsqlDbType.Text,(object?)input.Job ?? DBNull.Value);
        await log.ExecuteNonQueryAsync(ct);
        return balance;
    }
}
