using Npgsql;
using Microsoft.AspNetCore.DataProtection;

var provision = args.FirstOrDefault() == "provision";
var builder = WebApplication.CreateBuilder(provision ? [] : args);
if (provision)
{
    await Sessions.Provision(args, builder.Configuration);
    return;
}
// Keep record IDs, search terms and query strings out of request logs.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.AspNetCore.Routing", LogLevel.Warning);
builder.Logging.AddFilter("Npgsql", LogLevel.Warning);
var demo = builder.Configuration.GetValue<bool>("PortalDemo");
if (demo)
    builder.Services.AddDataProtection().SetApplicationName("CompanyPortal.Demo");
Sessions.Configure(builder.Services, demo);
builder.Services.AddSingleton(_ => PortalDb.Connect(builder.Configuration));
builder.Services.AddHostedService<PayrollWorker>();
var app = builder.Build();

app.Use(async (context, next) =>
{
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'self'; object-src 'none'; form-action 'self'";
    context.Response.Headers.CacheControl = "no-store";
    if (context.Request.Method != "GET" && context.Request.Headers["X-Portal-Request"] != "1")
    {
        context.Response.StatusCode = 403;
        return;
    }
    try
    {
        await next();
    }
    catch (PostgresException ex) when (!context.Response.HasStarted &&
        ex.SqlState is "23505" or "23503" or "23514" or "22003" or "40001" or "40P01")
    {
        var conflict = ex.SqlState is "23505" or "40001" or "40P01";
        await Results.Problem(statusCode: conflict ? 409 : 400,
            title: conflict ? "登録済み、または他の操作と競合しました。" : "参照先または入力値が不正です。")
            .ExecuteAsync(context);
    }
    catch (NpgsqlException ex) when (!context.Response.HasStarted)
    {
        app.Logger.LogError("Database request failed: {State}", ex.SqlState);
        await Results.Problem(statusCode: 503, title: "データベースに接続できません。").ExecuteAsync(context);
    }
    catch (Exception) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
    {
        app.Logger.LogError("Request failed. Trace ID: {TraceId}", context.TraceIdentifier);
        await Results.Problem(statusCode: 500, title: "Request failed.").ExecuteAsync(context);
    }
});

Sessions.Map(app);
app.MapPut("/api/password", Accounts.ChangePassword).RequireAuthorization().RequireRateLimiting("password");
var api = app.MapGroup("/api").RequireAuthorization(p=>p.RequireAuthenticatedUser().RequireClaim("state","active"));
Payroll.Map(api);
Accounts.Map(api);
Removals.Map(api);
DirectoryApi.Map(api);
Orders.Map(api);
Stock.Map(api);
Production.Map(api);
Quality.Map(api);
Attendance.Map(api);
Leave.Map(api);
Dashboard.Map(api);
Reports.Map(api);
Search.Map(api);
app.MapGet("/api/modules", (NpgsqlDataSource db, CancellationToken ct) =>
    PortalDb.Rows(db, "SELECT id, category, name, description FROM modules ORDER BY id", ct));
if (app.Environment.WebRootPath is { } root && File.Exists(Path.Combine(root, "index.html")))
{
    app.UseStaticFiles();
    app.MapFallback("/api/{**path}", () => Results.NotFound());
    app.MapFallbackToFile("index.html");
}
if (app.Configuration.GetValue<bool>("LaunchPortal"))
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        var url = app.Urls.SingleOrDefault();
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsLoopback && uri.Scheme == "http")
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url!) { UseShellExecute = true });
    });
}
app.Run();
