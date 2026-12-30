using System.Net;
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

    public Task<Delivery> TextNotice(Guid key, string phone, Notice notice, string linkKey, CancellationToken cancel) => commsservice.Send("v1/texts", $"{key}-text",
        new { to = phone, body = NoticeText.For(notice, Link(linkKey)), purpose = "transactional", reason = "follow_up_sent", references = About(key) }, cancel);

    /// <summary>The subject never names the customer.</summary>
    public Task TellOfficeNotSent(Guid key, Customer customer, SendTo to, CancellationToken cancel) => Email($"{key}-office", office,
        "A follow-up didn't reach a customer",
        $"<p>The follow-up for {WebUtility.HtmlEncode(customer.Name)} (ION account {WebUtility.HtmlEncode(customer.Id)}) may not have reached {WebUtility.HtmlEncode($"{to}")}.</p>"
            + "<p>Call the customer, then record their answers on the follow-up.</p>", "follow_up_not_sent", key, cancel);

    private string Link(string linkKey) => new Uri(pages, $"r/{linkKey}").AbsoluteUri;

    private static object[] About(Guid sent) => [new { kind = "follow_up_sent", id = $"{sent}" }];

    private Task<Delivery> Email(string key, string to, string subject, string html, string reason, Guid sent, CancellationToken cancel) =>
        commsservice.Send("v1/emails", key, new { to, subject, html, purpose = "transactional", reason, references = About(sent) }, cancel);
}

/// <summary>Until commsservice is set up here.</summary>
public sealed class SendingOff : IMessages, ITalk
{
    private const string Off = "Sending to customers isn't turned on yet.";

    public string? WhyNot(SendTo to) => Off;
    public Task<Delivery> EmailNotice(Guid key, string email, Notice notice, string linkKey, CancellationToken cancel) => throw new InvalidOperationException(Off);
    public Task<Delivery> TextNotice(Guid key, string phone, Notice notice, string linkKey, CancellationToken cancel) => throw new InvalidOperationException(Off);
    public Task TellOfficeNotSent(Guid key, Customer customer, SendTo to, CancellationToken cancel) => throw new InvalidOperationException(Off);
    public Task<Talk> Read(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel) => Task.FromResult(new Talk([], Enum.GetValues<Way>()));
    public Task<Reply?> LastReply(SendTo with, Way way, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel) => Task.FromResult<Reply?>(null);
    public Task<Reply?> EmailToAnswer(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel) => Task.FromResult<Reply?>(null);
    public Task<Delivery> Write(Guid id, Way way, string to, string text, Reply? answers, CancellationToken cancel) => throw new InvalidOperationException(Off);
}
