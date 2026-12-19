using System.Security.Claims;
using Npgsql;

internal static class Removals
{
    internal static void Map(RouteGroupBuilder api) =>
        api.MapDelete("/records/{area}/{key}",Remove).RequireAuthorization(p=>p.RequireRole("admin"));

    private static async Task<IResult> Remove(string area,string key,ClaimsPrincipal user,NpgsqlDataSource db,CancellationToken ct)
    {
        if (key.Length>100 || key.Any(char.IsControl)) return Results.BadRequest();
        // Preserve active dependencies and posted stock. The owner is not a permission check.
        var source=area switch
        {
            "announcements"=>"announcements WHERE code=$2",
            "partners"=>"partners WHERE code=$2",
            "departments"=>"departments WHERE code=$2 AND NOT EXISTS(SELECT FROM employees WHERE department=$2 AND portal_visible('employees',code))",
            "employees"=>"employees WHERE code=$2 AND department IS NOT NULL AND NOT EXISTS(SELECT FROM accounts WHERE employee=$2 AND enabled)",
            "items"=>"items WHERE code=$2 AND NOT EXISTS(SELECT FROM inventory WHERE item=$2 AND quantity>0) AND NOT EXISTS(SELECT FROM production_jobs WHERE product=$2 AND portal_visible('production',code)) AND NOT EXISTS(SELECT FROM order_lines WHERE item=$2 AND portal_visible('orders',order_code))",
            "warehouses"=>"warehouses WHERE code=$2 AND NOT EXISTS(SELECT FROM inventory WHERE warehouse=$2 AND quantity>0)",
            "orders"=>"orders WHERE code=$2 AND NOT EXISTS(SELECT FROM stock_movements WHERE order_code=$2) AND NOT EXISTS(SELECT FROM production_jobs WHERE order_code=$2 AND portal_visible('production',code))",
            "production"=>"production_jobs WHERE code=$2 AND NOT EXISTS(SELECT FROM stock_movements WHERE job=$2) AND NOT EXISTS(SELECT FROM production_materials WHERE job=$2)",
            "leave"=>"leave_requests WHERE id::text=$2",
            "attendance"=>"attendance WHERE employee||':'||extract(epoch FROM started_at)::text=$2 AND ended_at IS NOT NULL",
            "accounts"=>"accounts WHERE login=$2 AND NOT enabled AND NOT EXISTS(SELECT FROM credentials WHERE login=$2 AND is_admin)",
            _=>null
        };
        if(source is null) return Results.BadRequest();
        await using var conn=await db.OpenConnectionAsync(ct);
        await using var tx=await conn.BeginTransactionAsync(ct);
        await using var gate=new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext($1),-41)",conn,tx);
        gate.Parameters.AddWithValue(area+":"+key);
        await gate.ExecuteNonQueryAsync(ct);
        if(area=="orders") await Orders.LockOrder(conn,tx,key,ct);
        if(area=="production") await Quality.LockJob(conn,tx,key,ct);
        await using var cmd=new NpgsqlCommand($"""
            INSERT INTO portal_removals(area,record_key,removed_by)
            SELECT $1,$2,$3 FROM {source}
            ON CONFLICT DO NOTHING
            """,conn,tx);
        cmd.Parameters.AddWithValue(area);
        cmd.Parameters.AddWithValue(key);
        cmd.Parameters.AddWithValue(user.Identity!.Name!);
        if(await cmd.ExecuteNonQueryAsync(ct)!=1) return Results.Conflict();
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }
}
