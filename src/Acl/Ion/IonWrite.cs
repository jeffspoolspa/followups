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

    private sealed record Write(string State, string? IonId, string? Error);
}
