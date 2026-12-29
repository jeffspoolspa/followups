using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Presentation.SignIn;

/// <summary>Office staff sign in with their Supabase account. Technicians have accounts there too, so only the emails in
/// Office:Emails are let in, and taking one off the list ends its session.</summary>
internal static class StaffSignIn
{
    public sealed record Office(IReadOnlySet<string> Emails);
    public sealed record Attempt(string? Email, string? Password);

    public static void AddStaffSignIn(this IServiceCollection services, IConfiguration settings)
    {
        var office = new Office(settings.Needed("Office:Emails")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase));
        services.AddSingleton(office);

        var (url, key) = (settings.Needed("Supabase:Url"), settings.Needed("Supabase:PublishableKey"));
        services.AddHttpClient<SupabaseAccounts>(http =>
        {
            http.BaseAddress = new Uri(url.TrimEnd('/') + "/");
            http.DefaultRequestHeaders.Add("apikey", key);
            http.Timeout = TimeSpan.FromSeconds(10);
        });

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(cookie =>
        {
            cookie.Cookie.Name = "office";
            cookie.Cookie.SameSite = SameSiteMode.Lax;
            cookie.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            cookie.ExpireTimeSpan = TimeSpan.FromHours(12);
            cookie.LoginPath = "/sign-in";
            cookie.Events.OnRedirectToLogin = context =>
            {
                if (context.Request.Path.StartsWithSegments("/api")) context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                else context.Response.Redirect("/sign-in");
                return Task.CompletedTask;
            };
            cookie.Events.OnValidatePrincipal = async context =>
            {
                if (office.Emails.Contains(context.Principal!.Email())) return;
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync();
            };
        });
        services.AddAuthorizationBuilder().SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddSingleton(PartitionedRateLimiter.Create<string, string>(email =>
            RateLimitPartition.GetFixedWindowLimiter(email, _ => new() { PermitLimit = 10, Window = TimeSpan.FromMinutes(5) })));
    }

    public static string Email(this ClaimsPrincipal person) => person.FindFirstValue(ClaimTypes.Email) ?? "";

    public static void MapStaffSignIn(this WebApplication app)
    {
        app.MapGet("/sign-in", (IWebHostEnvironment host) => Results.File(host.WebRootFileProvider.GetFileInfo("sign-in.html").PhysicalPath!, "text/html")).AllowAnonymous();

        app.MapPost("/sign-in", async (Attempt attempt, Office office, SupabaseAccounts accounts, PartitionedRateLimiter<string> tries, HttpContext context, CancellationToken cancel) =>
        {
            var email = attempt.Email?.Trim().ToLowerInvariant() ?? "";
            // The same answer every time, so it doesn't tell anyone who is on the list. Ten tries in five minutes for each email.
            if (!office.Emails.Contains(email) || !tries.AttemptAcquire(email).IsAcquired || !await accounts.Check(email, attempt.Password ?? "", cancel))
                return Results.Json(new { problem = "That didn't match an office account. After ten tries, wait five minutes." }, statusCode: StatusCodes.Status401Unauthorized);
            await context.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.Email, email)], CookieAuthenticationDefaults.AuthenticationScheme)));
            return Results.NoContent();
        }).AllowAnonymous();

        app.MapPost("/sign-out", async (HttpContext context) =>
        {
            await context.SignOutAsync();
            return Results.NoContent();
        });
    }
}
