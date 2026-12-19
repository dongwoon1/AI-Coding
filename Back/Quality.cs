using System.Security.Claims;
using Npgsql;

internal static class Quality
{
    internal record Inspection(string? Heat, string? Verdict, string? Note, long? Previous);
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/production/{job}/inspections", List);
        api.MapPost("/production/{job}/inspections", Inspect).RequireAuthorization(p=>p.RequireRole("admin"));
    }
    private static async Task<IResult> List(string job, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!DirectoryApi.IsCode(job)) return Results.BadRequest();
        return await PortalDb.Rows(db, """
            SELECT i.id,i.job,i.heat,i.verdict,i.note,i.inspector,e.name,i.inspected_at AS inspected
            FROM inspections i JOIN employees e ON e.code=i.inspector WHERE job=$1 ORDER BY i.id DESC
            """,ct,job);
    }

    public static async Task LockJob(NpgsqlConnection conn,NpgsqlTransaction tx,string code,CancellationToken ct)
    {
        await using var cmd=new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext($1),0)",conn,tx);
        cmd.Parameters.AddWithValue(code);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<IResult> Inspect(string job, Inspection input, ClaimsPrincipal user,
        NpgsqlDataSource db, CancellationToken ct)
    {
        if (!DirectoryApi.IsCode(job) || string.IsNullOrWhiteSpace(input.Heat) || input.Heat.Length>48 ||
            input.Heat.Any(char.IsControl) || input.Verdict is not ("pass" or "hold") ||
            string.IsNullOrWhiteSpace(input.Note) || input.Note.Length>1000 || input.Note.Contains('\0') ||
            input.Previous is null or < 0) return Results.BadRequest();
        await using var conn=await db.OpenConnectionAsync(ct);
        await using var tx=await conn.BeginTransactionAsync(ct);
        await LockJob(conn,tx,job,ct);
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO inspections(job,heat,verdict,note,inspector)
            SELECT j.code,$2,$3,$4,$5 FROM production_jobs j WHERE portal_visible('production',j.code) AND j.code=$1
              AND NOT EXISTS(SELECT FROM stock_movements WHERE job=j.code)
              AND coalesce((SELECT max(id) FROM inspections WHERE job=j.code),0)=$6
            RETURNING id
            """,conn,tx);
        cmd.Parameters.AddWithValue(job);
        cmd.Parameters.AddWithValue(input.Heat.Trim());
        cmd.Parameters.AddWithValue(input.Verdict);
        cmd.Parameters.AddWithValue(input.Note.Trim());
        cmd.Parameters.AddWithValue(user.FindFirstValue("employee")!);
        cmd.Parameters.AddWithValue(input.Previous.Value);
        if(await cmd.ExecuteScalarAsync(ct) is not long id) return Results.Conflict();
        await tx.CommitAsync(ct);
        return Results.Created($"/api/production/{job}/inspections",new{id});
    }
}
