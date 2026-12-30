using System.Net;
using System.Net.Http.Json;
using Application.FollowUps;
using Application.Ports;
using Domain.FollowUps;

namespace Acl.Comms;

/// <summary>Email, through commsservice (its docs/api.md). It picks the sender, and never sends twice for one key.</summary>
/// <param name="commsservice">Has its address and this app's key.</param>
/// <param name="pages">Where customers open their link, such as https://approve.example.com/.</param>
/// <param name="office">Who hears that an email didn't go.</param>
/// <param name="onlyTo">When it has any, the only addresses a follow-up can go to. For trying it out.</param>
public sealed class CommsMessages(HttpClient commsservice, Uri pages, string office, IReadOnlyCollection<string> onlyTo) : IMessages
{
    public string? WhyNot(string to) => onlyTo.Count == 0 || onlyTo.Contains(to, StringComparer.OrdinalIgnoreCase) ? null
        : "Sending is only being tested, so this address can't get an email yet.";

    public Task<bool> SendNotice(Guid key, string to, Notice notice, string linkKey, CancellationToken cancel)
    {
        var email = NoticeEmail.For(notice, new Uri(pages, $"r/{linkKey}").AbsoluteUri);
        return Send($"{key}", to, email.Subject, email.Html, "follow_up_sent", key, cancel);
    }

    /// <summary>The subject never names the customer.</summary>
    public Task TellOfficeNotSent(Guid key, Customer customer, string to, CancellationToken cancel) => Send($"{key}-office", office,
        "A follow-up email didn't go",
        $"<p>The follow-up for {WebUtility.HtmlEncode(customer.Name)} (ION account {WebUtility.HtmlEncode(customer.Id)}) couldn't be emailed to {WebUtility.HtmlEncode(to)}.</p>"
            + "<p>Call the customer, then record their answers on the follow-up.</p>", "follow_up_not_sent", key, cancel);

    /// <returns>False when commsservice or the provider refused it. Anything else that goes wrong throws, and is tried again with the same key.</returns>
    private async Task<bool> Send(string key, string to, string subject, string html, string reason, Guid sent, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/emails")
        {
            Content = JsonContent.Create(new { to, subject, html, purpose = "transactional", reason, references = new[] { new { kind = "follow_up_sent", id = $"{sent}" } } }),
        };
        request.Headers.Add("Idempotency-Key", key);
        using var answer = await commsservice.SendAsync(request, cancel);
        if (answer.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.BadRequest) return false;
        answer.EnsureSuccessStatusCode();
        return true;
    }
}

/// <summary>Until commsservice is set up here.</summary>
public sealed class SendingOff : IMessages
{
    private const string Off = "Sending to customers isn't turned on yet.";

    public string? WhyNot(string to) => Off;
    public Task<bool> SendNotice(Guid key, string to, Notice notice, string linkKey, CancellationToken cancel) => throw new InvalidOperationException(Off);
    public Task TellOfficeNotSent(Guid key, Customer customer, string to, CancellationToken cancel) => throw new InvalidOperationException(Off);
}
