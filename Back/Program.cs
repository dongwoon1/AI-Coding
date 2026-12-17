using Npgsql;

var provision = args.FirstOrDefault() == "provision";
var builder = WebApplication.CreateBuilder(provision ? [] : args);
if (provision)
{
    await Sessions.Provision(args, builder.Configuration);
    return;
}
Sessions.Configure(builder.Services);
builder.Services.AddSingleton(_ => PortalDb.Connect(builder.Configuration));
var app = builder.Build();

app.Use(async (context, next) =>
{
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
});

Sessions.Map(app);
var api = app.MapGroup("/api").RequireAuthorization();
Accounts.Map(api);
DirectoryApi.Map(api);
Orders.Map(api);
Stock.Map(api);
Production.Map(api);
Attendance.Map(api);
Dashboard.Map(api);
app.MapGet("/api/modules", (NpgsqlDataSource db, CancellationToken ct) =>
    PortalDb.Rows(db, "SELECT id, category, name, description FROM modules ORDER BY id", ct));
app.Run();
