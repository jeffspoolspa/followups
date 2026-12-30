using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.FollowUps;
using Application.Ports;
using Domain.FollowUps;

namespace Acl.Comms;

/// <summary>Email and texts, through commsservice (its docs/api.md). It picks the sender, and never sends twice for one key.</summary>
/// <param name="commsservice">Has its address and this app's key.</param>
/// <param name="pages">Where customers open their link, such as https://approve.example.com/.</param>
/// <param name="office">Who hears that a customer may have got nothing.</param>
/// <param name="onlyTo">When it has any, the only addresses and phone numbers a follow-up can go to. For trying it out.</param>
public sealed class CommsMessages(HttpClient commsservice, Uri pages, string office, IReadOnlyCollection<string> onlyTo) : IMessages
{
    private readonly HashSet<string> _onlyTo = new(onlyTo.Select(o => SendTo.PhoneIn(o) ?? o), StringComparer.OrdinalIgnoreCase);

    public string? WhyNot(SendTo to) => _onlyTo.Count == 0 ? null
        : to.Email is { } email && !_onlyTo.Contains(email) ? "Sending is only being tested, so this address can't get an email yet."
        : to.Phone is { } phone && !_onlyTo.Contains(phone) ? "Sending is only being tested, so this number can't get a text yet."
        : null;

    public Task<Delivery> EmailNotice(Guid key, string email, Notice notice, string linkKey, CancellationToken cancel)
    {
        var written = NoticeEmail.For(notice, Link(linkKey));
        return Email($"{key}", email, written.Subject, written.Html, "follow_up_sent", key, cancel);
    }

    public Task<Delivery> TextNotice(Guid key, string phone, Notice notice, string linkKey, CancellationToken cancel) => Send("v1/texts", $"{key}-text",
        new { to = phone, body = NoticeText.For(notice, Link(linkKey)), purpose = "transactional", reason = "follow_up_sent", references = About(key) }, cancel);

    /// <summary>The subject never names the customer.</summary>
    public Task TellOfficeNotSent(Guid key, Customer customer, SendTo to, CancellationToken cancel) => Email($"{key}-office", office,
        "A follow-up didn't reach a customer",
        $"<p>The follow-up for {WebUtility.HtmlEncode(customer.Name)} (ION account {WebUtility.HtmlEncode(customer.Id)}) may not have reached {WebUtility.HtmlEncode($"{to}")}.</p>"
            + "<p>Call the customer, then record their answers on the follow-up.</p>", "follow_up_not_sent", key, cancel);

    private string Link(string linkKey) => new Uri(pages, $"r/{linkKey}").AbsoluteUri;

    private static object[] About(Guid sent) => [new { kind = "follow_up_sent", id = $"{sent}" }];

    private Task<Delivery> Email(string key, string to, string subject, string html, string reason, Guid sent, CancellationToken cancel) =>
        Send("v1/emails", key, new { to, subject, html, purpose = "transactional", reason, references = About(sent) }, cancel);

    /// <summary>Anything that may still go when it is tried again with the same key throws.</summary>
    private async Task<Delivery> Send(string path, string key, object message, CancellationToken cancel)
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

/// <summary>Until commsservice is set up here.</summary>
public sealed class SendingOff : IMessages
{
    private const string Off = "Sending to customers isn't turned on yet.";

    public string? WhyNot(SendTo to) => Off;
    public Task<Delivery> EmailNotice(Guid key, string email, Notice notice, string linkKey, CancellationToken cancel) => throw new InvalidOperationException(Off);
    public Task<Delivery> TextNotice(Guid key, string phone, Notice notice, string linkKey, CancellationToken cancel) => throw new InvalidOperationException(Off);
    public Task TellOfficeNotSent(Guid key, Customer customer, SendTo to, CancellationToken cancel) => throw new InvalidOperationException(Off);
}
