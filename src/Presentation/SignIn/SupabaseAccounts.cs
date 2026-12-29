using System.Net;

namespace Presentation.SignIn;

/// <summary>Checks a password against the staff accounts in Supabase. It keeps nothing Supabase returns.</summary>
public sealed class SupabaseAccounts(HttpClient http)
{
    public async Task<bool> Check(string email, string password, CancellationToken cancel)
    {
        using var answer = await http.PostAsJsonAsync("auth/v1/token?grant_type=password", new { email, password }, cancel);
        if (answer.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.UnprocessableEntity) return false;
        answer.EnsureSuccessStatusCode();
        var session = await answer.Content.ReadFromJsonAsync<Session>(cancel);
        return string.Equals(session?.User?.Email, email, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record Session(Account? User);
    private sealed record Account(string? Email);
}
