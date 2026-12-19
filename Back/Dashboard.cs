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
                WHERE portal_visible('orders',o.code) AND l.quantity>coalesce(m.moved,0)
                  AND NOT EXISTS(SELECT FROM order_cancellations WHERE order_code=o.code)
            ), jobs AS (
                SELECT due_on FROM production_jobs j
                WHERE portal_visible('production',j.code) AND NOT EXISTS(SELECT FROM stock_movements m WHERE m.job=j.code)
            )
            SELECT count(*) FILTER(WHERE kind='sale') AS sales,
                count(*) FILTER(WHERE kind='purchase') AS purchases,
                (SELECT count(*) FROM jobs) AS jobs,
                (SELECT count(*) FROM jobs WHERE due_on<(now() AT TIME ZONE 'Asia/Tokyo')::date) AS late
            FROM remaining
            """,ct));
        api.MapGet("/announcements", List);
        api.MapGet("/announcements/{code}", Detail);
        api.MapGet("/announcements/{code}/files/{id:guid}", Download);
        api.MapPost("/announcements", Publish).RequireAuthorization(p => p.RequireRole("admin"));
    }

    private static async Task<IResult> List(IConfiguration config, int? page, int? size, ClaimsPrincipal user,  NpgsqlDataSource db, CancellationToken ct)
    {
        if (!ListPage.TryRead(page,size,user,out var limit,out var offset)) return Results.BadRequest();
        if (page is < 1 or > 1000000) return Results.BadRequest();
        return await PortalDb.Rows(db, """
            SELECT a.code,a.title,left(a.body,600) AS body,length(a.body)>600 AS more,e.name AS author,t.published,
              CASE WHEN e.code<>'SYSADMIN' THEN d.name END AS department,
              e.code='SYSADMIN' AS external,h.profile->>'position' AS position,
              coalesce(nullif($3::text,''),CASE WHEN e.code='SYSADMIN' THEN 'admin01@example.invalid' ELSE
                h.profile->>'email' END) AS email,count(*) OVER() AS total
            FROM announcements a JOIN employees e ON a.author=e.code
            LEFT JOIN departments d ON d.code=e.department
            LEFT JOIN LATERAL (SELECT profile FROM directory_history WHERE kind='employees' AND code=e.code
              ORDER BY revision DESC LIMIT 1) h ON true
            LEFT JOIN announcement_times t ON t.code=a.code
            WHERE portal_visible('announcements',a.code) ORDER BY t.published DESC NULLS LAST,a.code DESC LIMIT $2 OFFSET $1
            """,ct,offset,limit,config["NoticeContact"]??"");
    }

    private static Task<IResult> Detail(IConfiguration config,string code,NpgsqlDataSource db,CancellationToken ct) =>
        PortalDb.Rows(db,"""
            SELECT a.title,a.body,e.name AS author,t.published,
              CASE WHEN e.code<>'SYSADMIN' THEN d.name END AS department,
              e.code='SYSADMIN' AS external,h.profile->>'position' AS position,
              coalesce(nullif($2::text,''),CASE WHEN e.code='SYSADMIN' THEN 'admin01@example.invalid' ELSE
                h.profile->>'email' END) AS email,
              coalesce((SELECT jsonb_agg(jsonb_build_object('id',id,'name',filename,'type',media_type,
                'size',octet_length(payload)) ORDER BY filename) FROM announcement_files WHERE notice=a.code),'[]') AS files
            FROM announcements a JOIN employees e ON a.author=e.code
            LEFT JOIN departments d ON d.code=e.department
            LEFT JOIN LATERAL (SELECT profile FROM directory_history WHERE kind='employees' AND code=e.code
              ORDER BY revision DESC LIMIT 1) h ON true
            LEFT JOIN announcement_times t ON t.code=a.code WHERE a.code=$1 AND portal_visible('announcements',a.code)
            """,ct,code,config["NoticeContact"]??"");

    private static async Task<IResult> Download(string code,Guid id,bool? save,HttpContext context,NpgsqlDataSource db,CancellationToken ct)
    {
        await using var cmd=db.CreateCommand("SELECT filename,media_type,payload FROM announcement_files WHERE notice=$1 AND id=$2 AND portal_visible('announcements',notice)");
        cmd.Parameters.AddWithValue(code);
        cmd.Parameters.AddWithValue(id);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        if(!await r.ReadAsync(ct)) return Results.NotFound();
        var type=r.GetString(1);
        var inline=save!=true && (type.StartsWith("image/") || type.StartsWith("video/"));
        context.Response.Headers.ContentSecurityPolicy="default-src 'none'; sandbox";
        return Results.File(r.GetFieldValue<byte[]>(2),type,inline?null:r.GetString(0),enableRangeProcessing:true);
    }

    private const int Limit=20*1024*1024;
    private static string? Format(string name,ReadOnlySpan<byte> data) =>
        Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".png" when data.StartsWith(new byte[]{137,80,78,71,13,10,26,10}) => "image/png",
            ".jpg" or ".jpeg" when data.StartsWith(new byte[]{255,216,255}) => "image/jpeg",
            ".webp" when data.Length>=12 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8) => "image/webp",
            ".mp4" when data.Length>=12 && data[4..].StartsWith("ftyp"u8) => "video/mp4",
            ".webm" when data.StartsWith(new byte[]{26,69,223,163}) => "video/webm",
            ".pdf" when data.StartsWith("%PDF-"u8) => "application/pdf",
            ".txt" when !data.Contains((byte)0) => "text/plain",
            _ => null
        };

    private static async Task<IResult> Publish(HttpRequest request,ClaimsPrincipal user,NpgsqlDataSource db,CancellationToken ct)
    {
        Announcement? input;
        var files=new List<(string Name,string Type,byte[] Data)>();
        if(request.HasFormContentType)
        {
            if(request.ContentLength is null or > Limit+131072) return Results.StatusCode(413);
            IFormCollection form;
            try { form=await request.ReadFormAsync(ct); }
            catch(InvalidDataException){return Results.BadRequest();}
            input=new Announcement(form["title"].ToString(),form["body"].ToString().ReplaceLineEndings("\n"));
            if(form.Files.Count>5 || form.Files.Sum(x=>x.Length)>Limit) return Results.StatusCode(413);
            foreach(var file in form.Files)
            {
                var name=file.FileName.Trim();
                if(file.Length==0 || name.Length is 0 or >160 || name.Any(char.IsControl) ||
                    name.IndexOfAny(['/', '\\', ':'])>=0 || name.Any(c=>char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
                    return Results.BadRequest();
                var data=new byte[(int)file.Length];
                await using var stream=file.OpenReadStream();
                await stream.ReadExactlyAsync(data,ct);
                var type=Format(name,data);
                if(type==null) return Results.BadRequest();
                files.Add((name,type,data));
            }
        }
        else if(request.HasJsonContentType())
        {
            try { input=await request.ReadFromJsonAsync<Announcement>(ct); }
            catch(System.Text.Json.JsonException){return Results.BadRequest();}
        }
        else return Results.StatusCode(415);
        if(input is null || string.IsNullOrWhiteSpace(input.Title) || input.Title.Length>100 || input.Title.Any(char.IsControl) ||
           string.IsNullOrWhiteSpace(input.Body) || input.Body.Length>10000 || input.Body.Contains('\0'))
            return Results.BadRequest();
        await using var conn=await db.OpenConnectionAsync(ct);
        await using var tx=await conn.BeginTransactionAsync(ct);
        await using var cmd=new NpgsqlCommand("""
            WITH published AS (
                INSERT INTO announcements(code,title,body,author) VALUES(gen_random_uuid()::text,$1,$2,$3)
                RETURNING code
            )
            INSERT INTO announcement_times(code) SELECT code FROM published RETURNING code
            """,conn,tx);
        cmd.Parameters.AddWithValue(input.Title.Trim());
        cmd.Parameters.AddWithValue(input.Body.Trim());
        cmd.Parameters.AddWithValue(user.FindFirstValue("employee")!);
        var code=(string)(await cmd.ExecuteScalarAsync(ct))!;
        foreach(var file in files)
        {
            await using var add=new NpgsqlCommand("INSERT INTO announcement_files(notice,filename,media_type,payload) VALUES($1,$2,$3,$4)",conn,tx);
            add.Parameters.AddWithValue(code);
            add.Parameters.AddWithValue(file.Name);
            add.Parameters.AddWithValue(file.Type);
            add.Parameters.AddWithValue(file.Data);
            await add.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return Results.Created("/api/announcements/"+code,new { code });
    }
}
