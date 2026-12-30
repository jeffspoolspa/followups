using System.Net;
using System.Net.Http.Json;

namespace Acl.Ion;

/// <summary>One recorded write through ionservice (its docs/client-guide.md, "Writes").</summary>
internal static class IonWrite
{
    /// <summary>Gives back ION's id for what was made, or why it was refused. Throws while neither is known, and is then asked again with the same key.</summary>
    public static async Task<(string? Id, string? Refused)> Post(HttpClient ionservice, string path, Guid key, string what, object body, CancellationToken cancel)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body), Headers = { { "Idempotency-Key", key.ToString() } } };
        using var answer = await ionservice.SendAsync(ask, cancel);
        if ((int)answer.StatusCode is 400 or 403 or 409 or 422) return (null, "ION couldn't take it. Add it in ION.");
        answer.EnsureSuccessStatusCode();
        var write = await answer.Content.ReadFromJsonAsync<Write>(cancel);
        return write switch
        {
            { State: "Done", IonId: { Length: > 0 } id } => (id, null),
            { State: "Failed" } => (null, string.IsNullOrWhiteSpace(write.Error) ? "ION refused it." : write.Error.Trim()),
            { State: "Unknown" } => (null, "ION may have added it without answering. Look in ION before asking again."),
            _ => throw new HttpRequestException($"{what} isn't in ION yet: {write?.Error ?? write?.State}"),
        };
    }

    /// <summary>One change to what ION already has (its docs/client-guide.md, "Direct edits"). Gives back why it was refused, or null once it is done. Throws while
    /// neither is known, or if ION's copy moved, and is then looked up and asked again.</summary>
    /// <param name="version">Of what was looked up. Part of the key, because a refusal of an older one is remembered with it.</param>
    public static async Task<string?> Change(HttpClient edits, HttpMethod method, string path, Guid key, int version, object body, CancellationToken cancel)
    {
        using var ask = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body), Headers = { { "Idempotency-Key", $"{key}:{version}" }, { "If-Match", $"\"{version}\"" } } };
        using var answer = await edits.SendAsync(ask, cancel);
        if ((int)answer.StatusCode is not (400 or 403 or 404 or 422)) { answer.EnsureSuccessStatusCode(); return null; }
        var why = answer.StatusCode == HttpStatusCode.UnprocessableEntity ? (await answer.Content.ReadFromJsonAsync<Refusal>(cancel))?.Message : null;
        return string.IsNullOrWhiteSpace(why) ? "ION couldn't take it. Change it in ION." : why.Trim();
    }

    private sealed record Refusal(string? Message);
    private sealed record Write(string State, string? IonId, string? Error);
}
