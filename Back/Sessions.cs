using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Npgsql;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;

internal static class Sessions
{
    private static readonly TimeSpan Lifetime=TimeSpan.FromHours(1);
    private const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;
    private static readonly PasswordHasher<string> Hasher = new();
    private static readonly string Dummy = Hasher.HashPassword("none", Guid.NewGuid().ToString());

    public static void Configure(IServiceCollection services, bool demo)
    {
        services.AddAuthentication(Scheme).AddCookie(options =>
        {
            options.Cookie.Name = demo ? "portal.demo.session" : "portal.session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.ExpireTimeSpan = Lifetime;
            options.SlidingExpiration = false;
            options.Events.OnRedirectToLogin = c => Denied(c, 401);
            options.Events.OnRedirectToAccessDenied = c => Denied(c, 403);
            options.Events.OnValidatePrincipal = async context =>
            {
                if (context.Properties.IssuedUtc is not { } issued || issued + Lifetime <= DateTimeOffset.UtcNow)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(Scheme);
                    return;
                }
                var db = context.HttpContext.RequestServices.GetRequiredService<NpgsqlDataSource>();
                var user = context.Principal!;
                await using var cmd = db.CreateCommand("""
                    SELECT 1 FROM accounts a JOIN credentials c USING(login)
                    WHERE login=$1 AND enabled AND c.version=$2 AND employee=$3 AND c.is_admin=$4
                    """);
                cmd.Parameters.AddWithValue(user.Identity!.Name!);
                cmd.Parameters.AddWithValue(Guid.Parse(user.FindFirstValue("version")!));
                cmd.Parameters.AddWithValue(user.FindFirstValue("employee")!);
                cmd.Parameters.AddWithValue(user.IsInRole("admin"));
                if (await cmd.ExecuteScalarAsync(context.HttpContext.RequestAborted) is null)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(Scheme);
                }
            };
        });
        services.AddAuthorization();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = 429;
            options.AddPolicy("password", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "local",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
            options.AddPolicy("signin", context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "local",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
        });
    }

    private static Task Denied(RedirectContext<CookieAuthenticationOptions> context, int status)
    {
        context.Response.StatusCode = status;
        return Task.CompletedTask;
    }

    public static void Map(WebApplication app)
    {
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapPost("/api/login", Login).RequireRateLimiting("signin");
        app.MapGet("/api/session", async (HttpContext context) =>
        {
            var auth=await context.AuthenticateAsync(Scheme);
            return Results.Ok(auth.Succeeded && auth.Properties?.IssuedUtc is { } issued
                ? Profile(auth.Principal!,issued) : null);
        });
        app.MapPost("/api/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync(Scheme);
            return Results.NoContent();
        });
    }

    private static object Profile(ClaimsPrincipal user,DateTimeOffset issued) => new
    {
        remainingMs = (int)Math.Clamp((issued+Lifetime-DateTimeOffset.UtcNow).TotalMilliseconds,0,Lifetime.TotalMilliseconds),
        login = user.Identity!.Name, employee = user.FindFirstValue("employee"),
        admin = user.IsInRole("admin"), pending = user.HasClaim("state","pending")
    };

    internal record LoginRequest(string? Login, string? Password);
    private static async Task<IResult> Login(LoginRequest request, HttpContext context,
        NpgsqlDataSource db, CancellationToken ct)
    {
        var login = request.Login?.Trim();
        if (string.IsNullOrWhiteSpace(login) || login.Length > 64 ||
            string.IsNullOrEmpty(request.Password) || request.Password.Length > 128)
            return Results.BadRequest();

        await using var cmd = db.CreateCommand("""
            SELECT employee, password_hash, is_admin, version,
                EXISTS(SELECT FROM pending_password_changes WHERE login=$1) FROM accounts
            JOIN credentials USING(login) WHERE login=$1 AND enabled
            """);
        cmd.Parameters.AddWithValue(login);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var found = await reader.ReadAsync(ct);
        var hash = found ? reader.GetString(1) : Dummy;
        if (Hasher.VerifyHashedPassword(login, hash, request.Password) == PasswordVerificationResult.Failed || !found)
            return Results.Unauthorized();

        var claims = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, login), new Claim("employee", reader.GetString(0)),
            new Claim(ClaimTypes.Role, reader.GetBoolean(2) ? "admin" : "staff"),
            new Claim("state", reader.GetBoolean(4)?"pending":"active"),
            new Claim("version", reader.GetGuid(3).ToString())
        }, Scheme);
        var user = new ClaimsPrincipal(claims);
        var issued=DateTimeOffset.UtcNow;
        await context.SignInAsync(Scheme, user, new AuthenticationProperties { IssuedUtc=issued,ExpiresUtc=issued+Lifetime,AllowRefresh=false });
        return Results.Ok(Profile(user,issued));
    }

    // Local-only provisioning. There is no public registration endpoint.
    public static async Task Provision(string[] args, IConfiguration config)
    {
        if (args.Length != 4 || args[3] is not ("admin" or "staff") ||
            !System.Text.RegularExpressions.Regex.IsMatch(args[1], @"^[a-zA-Z0-9._-]{2,64}$"))
            throw new ArgumentException("Usage: provision <login> <employee code> <admin|staff>");
        string password;
        while (true)
        {
            var input = ReadPassword("New password (12-128 characters): ");
            if (input is null) { Environment.ExitCode = 1; return; }
            if (input.Length is < 12 or > 128 || string.IsNullOrWhiteSpace(input))
            {
                Console.Error.WriteLine("Use 12-128 characters, not just spaces. Please try again.");
                continue;
            }
            var confirmation = ReadPassword("Repeat password: ");
            if (confirmation is null) { Environment.ExitCode = 1; return; }
            if (input != confirmation)
            {
                Console.Error.WriteLine("Passwords do not match. Please enter both again.");
                continue;
            }
            password = input;
            break;
        }
        await using var db = PortalDb.Connect(config, true);
        await using var cmd = db.CreateCommand("""
            WITH assigned AS (
              INSERT INTO accounts(login,employee,enabled) VALUES ($1,$2,true)
              ON CONFLICT (login) DO UPDATE SET enabled=true
              WHERE accounts.employee=excluded.employee RETURNING login
            ), provisioned AS (
            INSERT INTO credentials(login,password_hash,is_admin) SELECT login,$3,$4 FROM assigned
            ON CONFLICT (login) DO UPDATE SET password_hash=excluded.password_hash,
              is_admin=excluded.is_admin, version=gen_random_uuid() RETURNING login
            )
            INSERT INTO account_events(login,action,actor) SELECT login,'provisioned',login FROM provisioned
            """);
        cmd.Parameters.AddWithValue(args[1]);
        cmd.Parameters.AddWithValue(args[2]);
        cmd.Parameters.AddWithValue(Hasher.HashPassword(args[1], password));
        cmd.Parameters.AddWithValue(args[3] == "admin");
        if (await cmd.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("Account mismatch.");
        Console.WriteLine("Account configured.");
    }

    private static string? ReadPassword(string prompt)
    {
        Console.Write(prompt);
        if (Console.IsInputRedirected) return Console.ReadLine();
        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return text.ToString(); }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0)
                {
                    text.Length--;
                    Console.Write("\b \b");
                }
                continue;
            }
            if (!char.IsControl(key.KeyChar))
            {
                text.Append(key.KeyChar);
                Console.Write('*');
            }
        }
    }
}
