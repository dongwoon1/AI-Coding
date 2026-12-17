using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(_ => PortalDb.Connect(builder.Configuration));
var app = builder.Build();

app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    try
    {
        await next();
    }
    catch (NpgsqlException ex) when (!context.Response.HasStarted)
    {
        app.Logger.LogError("Database request failed: {State}", ex.SqlState);
        await Results.Problem(statusCode: 503, title: "データベースに接続できません。").ExecuteAsync(context);
    }
});

app.MapGet("/api/modules", (NpgsqlDataSource db, CancellationToken ct) =>
    PortalDb.Rows(db, "SELECT id, category, name, description FROM modules ORDER BY id", ct));
app.Run();
