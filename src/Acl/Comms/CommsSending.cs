using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;

namespace Acl.Comms;

/// <summary>One send through commsservice, and how it ended.</summary>
internal static class CommsSending
{
    /// <summary>Anything that may still go when it is tried again with the same key throws.</summary>
    public static async Task<Delivery> Send(this HttpClient commsservice, string path, string key, object message, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(message) };
        request.Headers.Add("Idempotency-Key", key);
        using var answer = await commsservice.SendAsync(request, cancel);
        if (answer.IsSuccessStatusCode) return Delivery.Taken;

        var said = await Said(answer, cancel);
        // A repeated text is never sent again, so its answer stays this one. A repeated email is, so it is tried again
        if (path == "v1/texts" && said?.Status == "unconfirmed") return Delivery.Unsure;
        // An earlier try got there, but the notice has changed since, so there is no telling how that one ended
        if (said?.Code == "idempotency_mismatch") return Delivery.Unsure;
        if (answer.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest) return Delivery.Refused;
        throw new HttpRequestException($"commsservice answered {(int)answer.StatusCode}", null, answer.StatusCode);
    }

    private static async Task<Answered?> Said(HttpResponseMessage answer, CancellationToken cancel)
    {
        try { return await answer.Content.ReadFromJsonAsync<Answered>(cancel); }
        catch (JsonException) { return null; }
    }

    /// <summary>A send that didn't go has a status, and a request it wouldn't take has a code.</summary>
    private sealed record Answered(string? Status, string? Code);
}
