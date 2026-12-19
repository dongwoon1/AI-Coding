using Npgsql;
using System.Security.Claims;
using System.Net.Mail;
using System.Net;
using System.Globalization;

internal static class Payroll
{
    internal record Change(string[]? Keys, int Stage, decimal? Amount, string? Outcome);
    static string Actor(ClaimsPrincipal user) => user.FindFirstValue("employee")!;
    static bool Month(string? value, out DateOnly m) =>
        DateOnly.TryParseExact(value+"-01","yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out m)
        && m.Year is >= 2000 and < 9999;

    internal static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/pay/access", (ClaimsPrincipal u,NpgsqlDataSource db,CancellationToken ct) =>
            PortalDb.Rows(db,"""
            SELECT coalesce(head OR manager OR president,false) OR $2 AS review,
              coalesce(department='D08',false) OR $2 AS lines,
              coalesce(department IN ('D06','D08') OR president,false) OR $2 AS salary,
              coalesce(department='D06',false) AS hr,coalesce(head,false) AS head,department,
              CASE WHEN department='D08' OR $2 THEN (SELECT to_char(max(period),'YYYY-MM') FROM pay_reports) END AS latest
            FROM (SELECT $1::text AS code) me LEFT JOIN pay_people USING(code)
            """,ct,Actor(u),u.IsInRole("admin")));
        api.MapGet("/pay/window", (string notice,ClaimsPrincipal u,NpgsqlDataSource db,CancellationToken ct) =>
            PortalDb.Rows(db,"""
            SELECT (now() AT TIME ZONE 'America/New_York')::date BETWEEN opens AND opens+14
            AND EXISTS(SELECT FROM pay_people WHERE code=$1) AS active,
            c.id IS NOT NULL AS requested,b.sent IS NOT NULL AS sent FROM salary_windows w
            LEFT JOIN salary_cases c ON c.notice=w.notice AND c.employee=$1
            LEFT JOIN pay_mail b ON b.case_id=c.id AND recipient='hr'
            WHERE w.notice=$2 AND portal_visible('announcements',w.notice)
            """,ct,Actor(u),notice));
        api.MapGet("/pay/list/{area}", List);
        api.MapPost("/pay/{actionName}", ChangeState);
    }

    static async Task<IResult> List(string area,string? month,ClaimsPrincipal u,NpgsqlDataSource db,CancellationToken ct)
    {
        var actor=Actor(u);
        var admin=u.IsInRole("admin");
        await using var check=db.CreateCommand("""
            SELECT CASE $2 WHEN 'review' THEN head OR manager OR president
              WHEN 'lines' THEN department='D08' WHEN 'salary' THEN department IN ('D06','D08') OR president END
            FROM pay_people WHERE code=$1
            """);
        check.Parameters.AddWithValue(actor);
        check.Parameters.AddWithValue(area);
        if (!admin && await check.ExecuteScalarAsync(ct) is not true) return Results.Forbid();
        if (area=="salary") return await PortalDb.Rows(db,"""
            SELECT c.*,p.name,p.team,p.department,coalesce(pay_step($1)=stage AND stage BETWEEN 1 AND 4 AND employee<>$1,false) AS eligible,
              EXISTS(SELECT FROM pay_people WHERE code=$1 AND department='D06') AND employee<>$1 AND stage=0 AS editable,
              (SELECT annual FROM pay_rates WHERE employee=p.code AND effective<=current_date ORDER BY effective DESC LIMIT 1) AS annual,
              (SELECT sent IS NOT NULL FROM pay_mail WHERE case_id=c.id AND recipient=CASE WHEN stage=0 THEN 'hr' ELSE 'finance' END) AS sent,
              (SELECT string_agg(e.name,' → ' ORDER BY step) FROM salary_signatures s JOIN employees e ON e.code=s.actor WHERE case_id=c.id) AS signed
            FROM salary_cases c JOIN pay_people p ON p.code=c.employee ORDER BY requested DESC,id
            """,ct,actor);
        if (!Month(month,out var m)) return Results.BadRequest();
        if (area=="lines") return await PortalDb.Rows(db,"""
            SELECT l.*,d.name AS team,r.submitted_by,r.submitted_at,processed_by IS NULL AND
              EXISTS(SELECT FROM pay_people WHERE code=$1 AND department='D08') AS eligible
            FROM pay_lines l JOIN departments d ON d.code=l.department JOIN pay_reports r USING(department,period)
            WHERE l.period=$2 ORDER BY team,l.name,l.employee
            """,ct,actor,m);
        if (area!="review") return Results.NotFound();
        return await PortalDb.Rows(db,"""
            SELECT r.*,coalesce(NOT submitted AND NOT unfinished AND employee<>$1 AND
              $2::date+interval '1 month -1 day'<=(now() AT TIME ZONE 'Asia/Tokyo')::date AND
              ((needed='president' AND a.president) OR (r.department=a.department AND
              ((needed='manager' AND a.manager) OR (needed='head' AND a.head)))),false) AS eligible
            FROM pay_review($2) r LEFT JOIN pay_people a ON a.code=$1
            WHERE $3 OR (a.department=r.department AND (a.head OR a.manager)) OR (a.president AND
              EXISTS(SELECT FROM pay_people WHERE code=r.employee AND head))
            ORDER BY r.team,r.name,r.employee
            """,ct,actor,m,admin);
    }

    static async Task<IResult> ChangeState(string actionName,string? month,Change input,ClaimsPrincipal u,NpgsqlDataSource db,CancellationToken ct)
    {
        var actor=Actor(u);
        var keys=input.Keys ?? [];
        if (keys.Length>1000 || keys.Any(string.IsNullOrWhiteSpace)) return Results.BadRequest();
        async Task<IResult> Run(string sql,params object[] args)
        {
            await using var cmd=db.CreateCommand(sql);
            cmd.Parameters.AddWithValue(actor);
            foreach(var arg in args) cmd.Parameters.AddWithValue(arg);
            return await cmd.ExecuteScalarAsync(ct) is null ? Results.Conflict() : Results.Ok(new {ok=true});
        }
        if(actionName=="request" && keys.Length==1)
            return await Run("""
              WITH added AS (
               INSERT INTO salary_cases(employee,notice) SELECT $1,notice FROM salary_windows
               WHERE notice=$2 AND portal_visible('announcements',notice) AND EXISTS(SELECT FROM pay_people WHERE code=$1)
               AND (now() AT TIME ZONE 'America/New_York')::date BETWEEN opens AND opens+14
               ON CONFLICT DO NOTHING RETURNING id)
              INSERT INTO pay_mail(case_id,recipient) SELECT id,'hr' FROM added RETURNING id
              """,keys[0]);
        if(actionName is "result" or "decide")
        {
            if(keys.Length==0 || keys.Any(k=>!Guid.TryParse(k,out _))) return Results.BadRequest();
            var ids=keys.Select(Guid.Parse).ToArray();
            if(actionName=="decide") return await Run("SELECT true FROM pay_decide($1,$2,$3)",ids,input.Stage);
            if(keys.Length!=1 || input.Outcome is not ("agreed" or "failed") ||
              (input.Outcome=="agreed" && (input.Amount is null or <=0 or >999999999999.99m || decimal.Round(input.Amount.Value,2)!=input.Amount)))
              return Results.BadRequest();
            return await Run("""
              WITH recorded AS (
               UPDATE salary_cases SET outcome=$3,proposed=CASE WHEN $3='agreed' THEN $4::numeric END,
               recorded_by=$1,recorded_at=now(),stage=1 WHERE id=$2 AND employee<>$1 AND stage=0
               AND EXISTS(SELECT FROM pay_people WHERE code=$1 AND department='D06') RETURNING id)
              INSERT INTO pay_mail(case_id,recipient) SELECT id,'finance' FROM recorded RETURNING id
              """,ids[0],input.Outcome,input.Amount??0m);
        }
        if(!Month(month,out var m)) return Results.BadRequest();
        return actionName switch {
            "approve" when keys.Length>0 => await Run("SELECT true FROM pay_approve($1,$2,$3)",m,keys),
            "submit" => await Run("SELECT true FROM pay_submit($1,$2)",m),
            "process" when keys.Length==1 => await Run("""
                UPDATE pay_lines SET processed_by=$1,processed_at=now() WHERE employee=$3 AND period=$2 AND processed_by IS NULL
                AND EXISTS(SELECT FROM pay_people WHERE code=$1 AND department='D08') RETURNING employee
                """,m,keys[0]),
            _ => Results.BadRequest()
        };
    }
}

internal sealed class PayrollWorker(NpgsqlDataSource db,IConfiguration config,ILogger<PayrollWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while(!ct.IsCancellationRequested)
        {
            try
            {
                await using var publish=db.CreateCommand("SELECT pay_publish()");
                await publish.ExecuteNonQueryAsync(ct);
                var settings=config.GetSection("PayrollMail");
                if(!config.GetValue<bool>("PortalDemo") && settings.GetValue<bool>("Enabled") &&
                   new[]{"Host","From","User","Password","HR","Finance"}.All(k=>!string.IsNullOrWhiteSpace(settings[k])))
                    for(int i=0;i<20 && await SendNext(settings,ct);i++) {}
            }
            catch(Exception) when (!ct.IsCancellationRequested) { log.LogWarning("Payroll worker unavailable. Retrying in one minute."); }
            await Task.Delay(TimeSpan.FromMinutes(1),ct);
        }
    }

    async Task<bool> SendNext(IConfiguration s,CancellationToken ct)
    {
        await using var conn=await db.OpenConnectionAsync(ct);
        await using var tx=await conn.BeginTransactionAsync(ct);
        await using var pick=new NpgsqlCommand("""
          SELECT b.id,b.recipient,c.employee,e.name,c.notice,c.outcome,c.proposed FROM pay_mail b
          JOIN salary_cases c ON c.id=b.case_id JOIN employees e ON e.code=c.employee
          WHERE sent IS NULL AND retry_at<=now() ORDER BY queued LIMIT 1 FOR UPDATE OF b SKIP LOCKED
          """,conn,tx);
        await using var row=await pick.ExecuteReaderAsync(ct);
        if(!await row.ReadAsync(ct)) return false;
        var id=row.GetGuid(0);
        var hr=row.GetString(1)=="hr";
        var body=$"{row[4]} | {row[3]} ({row[2]})\n"+(hr?"Please arrange an offline salary discussion.":
            row.IsDBNull(6)?"No agreement.":$"Agreed annual salary pending approval: USD {row.GetDecimal(6).ToString("F2",CultureInfo.InvariantCulture)}");
        await row.CloseAsync();
        var sent=false;
        try
        {
            using var smtp=new SmtpClient(s["Host"]!,s.GetValue("Port",587)) {
                EnableSsl=true,Credentials=new NetworkCredential(s["User"],s["Password"]) };
            using var mail=new MailMessage(s["From"]!,s[hr?"HR":"Finance"]!,hr?"Salary discussion request":"Salary review outcome",body);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            await smtp.SendMailAsync(mail,timeout.Token);
            sent=true;
        }
        catch(Exception) when(!ct.IsCancellationRequested) { log.LogWarning("Payroll email deferred."); }
        await using var update=new NpgsqlCommand("""
          UPDATE pay_mail SET sent=CASE WHEN $2 THEN now() END,attempts=attempts+1,
             retry_at=now()+interval '15 minutes' WHERE id=$1
          """,conn,tx);
        update.Parameters.AddWithValue(id);
        update.Parameters.AddWithValue(sent);
        await update.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
