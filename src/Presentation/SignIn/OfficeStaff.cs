using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Presentation.SignIn;

/// <summary>The web app sends the Supabase token of whoever is signed in. This asks Supabase whose it is, then lets in only the
/// emails in Office:Emails, because technicians have accounts there too. Only the technicians' form also takes Technicians:Emails.</summary>
internal static class OfficeStaff
{
    private const string Scheme = "Supabase";

    /// <summary>The policy of the technicians' form. Everything else is for the office only.</summary>
    public const string OrTechnicians = "Office or technicians";

    public static void AddOfficeStaff(this IServiceCollection services, IConfiguration settings)
    {
        var emails = Listed(settings.Needed("Office:Emails"));
        var technicians = Listed(settings["Technicians:Emails"] ?? "");
        var (url, key) = (settings.Needed("Supabase:Url"), settings.Needed("Supabase:PublishableKey"));

        services.AddHttpClient<SupabaseAccounts>(http =>
        {
            http.BaseAddress = new Uri(url.TrimEnd('/') + "/");
            http.DefaultRequestHeaders.Add("apikey", key);
            http.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddAuthentication(Scheme).AddScheme<AuthenticationSchemeOptions, TokenHandler>(Scheme, null);
        services.AddAuthorizationBuilder().SetFallbackPolicy(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser().RequireAssertion(context => emails.Contains(context.User.Email())).Build())
            .AddPolicy(OrTechnicians, policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
                context.User.Email() is var email && (emails.Contains(email) || technicians.Contains(email) || technicians.Contains(Domain(email)))));
    }

    private static HashSet<string> Listed(string emails) =>
        emails.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>@example.com. Listing it lets in every account there.</summary>
    private static string Domain(string email) => email[Math.Max(email.LastIndexOf('@'), 0)..];

    public static string Email(this ClaimsPrincipal person) => person.FindFirstValue(ClaimTypes.Email) ?? "";

    private sealed class TokenHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory log, UrlEncoder encoder, SupabaseAccounts accounts)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, log, encoder)
    {
        protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var sent)
                || !sent.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(sent.Parameter))
                return AuthenticateResult.NoResult();
            var email = await accounts.WhoseIs(sent.Parameter, Context.RequestAborted);
            if (email is null) return AuthenticateResult.Fail("Supabase doesn't accept that token.");
            var person = new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.Email, email)], Scheme.Name));
            return AuthenticateResult.Success(new AuthenticationTicket(person, Scheme.Name));
        }
    }
}

internal sealed class SupabaseAccounts(HttpClient http)
{
    /// <summary>The confirmed email a token belongs to, or null if Supabase no longer accepts it.</summary>
    public async Task<string?> WhoseIs(string token, CancellationToken cancel)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, "auth/v1/user") { Headers = { Authorization = new("Bearer", token) } };
        using var answer = await http.SendAsync(ask, cancel);
        if (answer.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return null;
        answer.EnsureSuccessStatusCode();
        var account = await answer.Content.ReadFromJsonAsync<Account>(cancel);
        return account?.ConfirmedAt is null || string.IsNullOrEmpty(account.Email) ? null : account.Email.ToLowerInvariant();
    }

    private sealed record Account(string? Email, [property: JsonPropertyName("email_confirmed_at")] DateTimeOffset? ConfirmedAt);
}
