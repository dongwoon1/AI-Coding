using Npgsql;
using System.Security.Claims;

internal static class Leave
{
    internal record Application(Guid Id,string? Category,DateOnly? Starts,DateOnly? Ends,string? Note);
    internal record Decision(string? Status,string? Note);

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/leave",List);
        api.MapPost("/leave",Apply);
        api.MapPut("/leave/{id:guid}",Decide);
    }

    private static async Task<IResult> List(string? scope, string? status, int? page, int? size,
        ClaimsPrincipal user, NpgsqlDataSource db, CancellationToken ct)
    {
        if (!ListPage.TryRead(page,size,user,out var limit,out var offset)) return Results.BadRequest();
        if (scope is not (null or "self" or "review") ||
            status is not (null or "all" or "pending" or "approved" or "rejected" or "withdrawn") ||
            page is <1 or >1000000) return Results.BadRequest();
        if (scope=="review" && !user.IsInRole("admin")) return Results.Forbid();
        return await PortalDb.Rows(db,"""
            SELECT r.id,r.employee,e.name,r.category,r.starts,r.ends,r.note,r.status,r.submitted,
                r.reviewer,v.name AS approver,r.review_note AS comment,r.reviewed,count(*) OVER() AS total
            FROM leave_requests r JOIN employees e ON e.code=r.employee
            LEFT JOIN employees v ON v.code=r.reviewer
            WHERE portal_visible('leave',r.id::text) AND (r.employee<>$1)=$2 AND ($3='all' OR r.status=$3)
            ORDER BY r.submitted DESC,r.id LIMIT $5 OFFSET $4
            """,ct,user.FindFirstValue("employee")!,scope=="review",status??"all",offset,limit);
    }

    private static async Task<IResult> Apply(Application input, ClaimsPrincipal user, NpgsqlDataSource db,CancellationToken ct)
    {
        if (input.Id==Guid.Empty || input.Category is not ("paid" or "special" or "other") ||
            input.Starts is not DateOnly start || input.Ends is not DateOnly end || end<start ||
            start.Year<1900 || end.Year>9998 || input.Note?.Length>500 || input.Note?.Contains('\0')==true)
            return Results.BadRequest();
        var employee=user.FindFirstValue("employee")!;
        if (employee=="SYSADMIN") return Results.Forbid();
        await using var conn=await db.OpenConnectionAsync(ct);
        await using var tx=await conn.BeginTransactionAsync(ct);
        await using var gate=new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext($1),-2)",conn,tx);
        gate.Parameters.AddWithValue(employee);
        await gate.ExecuteNonQueryAsync(ct);
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO leave_requests(id,employee,category,starts,ends,note)
            SELECT $1,$2,$3,$4,$5,$6 WHERE NOT EXISTS (
                SELECT FROM leave_requests WHERE portal_visible('leave',id::text) AND employee=$2 AND status IN ('pending','approved')
                  AND starts<=$5 AND ends>=$4)
            """,conn,tx);
        cmd.Parameters.AddWithValue(input.Id);
        cmd.Parameters.AddWithValue(employee);
        cmd.Parameters.AddWithValue(input.Category);
        cmd.Parameters.AddWithValue(start);
        cmd.Parameters.AddWithValue(end);
        cmd.Parameters.AddWithValue(input.Note?.Trim()??"");
        if (await cmd.ExecuteNonQueryAsync(ct)!=1) return Results.Conflict();
        await tx.CommitAsync(ct);
        return Results.Created("/api/leave",new{input.Id});
    }

    private static async Task<IResult> Decide(Guid id,Decision input,ClaimsPrincipal user,NpgsqlDataSource db,CancellationToken ct)
    {
        if (input.Status is not ("approved" or "rejected" or "withdrawn") || input.Note?.Length>500 ||
            input.Note?.Contains('\0')==true || (input.Status=="rejected" && string.IsNullOrWhiteSpace(input.Note)))
            return Results.BadRequest();
        var withdraw=input.Status=="withdrawn";
        if (!withdraw && !user.IsInRole("admin")) return Results.Forbid();
        await using var cmd=db.CreateCommand("""
            UPDATE leave_requests SET status=$1,review_note=$2,reviewer=$3,reviewed=clock_timestamp()
            WHERE portal_visible('leave',id::text) AND id=$4 AND status='pending' AND (employee=$3)=$5
            """);
        cmd.Parameters.AddWithValue(input.Status);
        cmd.Parameters.AddWithValue(input.Note?.Trim()??"");
        cmd.Parameters.AddWithValue(user.FindFirstValue("employee")!);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(withdraw);
        return await cmd.ExecuteNonQueryAsync(ct)==1?Results.NoContent():Results.Conflict();
    }
}
