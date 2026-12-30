using System.Net;
using System.Text;
using System.Text.Json;
using Acl.Comms;
using Application.Ports;
using Domain.FollowUps;

namespace Acl.Tests;

/// <summary>Reading and answering a customer through commsservice, in the shapes of its docs/api.md.</summary>
public class CommsConversationTests
{
    private static readonly DateTimeOffset Sent = new(2026, 12, 29, 15, 0, 0, TimeSpan.Zero);
    private static readonly SendTo To = new("pat@example.com", "(912) 555-0142");

    private static string Item(string id, string channel, string direction, int minute, string status = "received", string? reason = null, string? caller = null, string? subject = null, int? seconds = null) =>
        JsonSerializer.Serialize(new { id, channel, direction, status, reason, caller, subject, occurredAt = Sent.AddMinutes(minute), durationSeconds = seconds });

    private static string Page(params string[] items) => $$"""{"communications":[{{string.Join(",", items)}}],"next":null}""";
    private static string One(string item, object more)
    {
        var all = JsonSerializer.SerializeToNode(more)!.AsObject();
        all["communication"] = System.Text.Json.Nodes.JsonNode.Parse(item);
        return all.ToJsonString();
    }

    [Fact]
    public async Task Texts_emails_and_calls_are_read_with_their_words_oldest_first_without_what_other_apps_sent()
    {
        string text = Item("t1", "text", "inbound", 5), ours = Item("t0", "text", "outbound", 0, "delivered", "follow_up_sent", "followups"),
            typed = Item("t2", "text", "outbound", 6, "failed"), email = Item("e1", "email", "inbound", 3, subject: "Re: Items"),
            notice = Item("e0", "email", "outbound", 1, "sent", "follow_up_sent", "followups", "Items reported"), invoice = Item("e2", "email", "outbound", 4, "sent", "invoice_sent", "billing"), call = Item("c1", "call", "inbound", 7, "answered", seconds: 185), ringing = Item("c2", "call", "outbound", 8, "sent");
        using var comms = new Service
        {
            ["/v1/communications?phone=%28912%29%20555-0142&channel=text&since=2026-12-29T15%3A00%3A00.0000000%2B00%3A00&limit=20"] = Page(typed, text, ours),
            ["/v1/communications?email=pat%40example.com&channel=email&since=2026-12-29T15%3A00%3A00.0000000%2B00%3A00&limit=20"] = Page(invoice, email, notice),
            ["/v1/communications?phone=%28912%29%20555-0142&channel=call&since=2026-12-29T15%3A00%3A00.0000000%2B00%3A00&limit=20"] = Page(ringing, call),
            ["/v1/communications/e0"] = One(notice, new { html = "<p>All of the notice</p>" }),
            ["/v1/communications/t0"] = One(ours, new { body = "Items reported" }),
            ["/v1/communications/t1"] = One(text, new { body = "Thursday?" }),
            ["/v1/communications/t2"] = One(typed, new { body = "Yes" }),
            ["/v1/communications/e1"] = One(email, new { text = "Go ahead.\n\nOn Tue, Dec 29, 2026 at 10:00 AM Jeff's Pool\n<billing@example.com> wrote:\n> Items reported", html = "<p>Go ahead.</p>" }),
            ["/v1/communications/c1"] = One(call, new { digest = new { summary = "They asked about Thursday." } }),
        };

        var read = await comms.Talk().Read(To, Sent, default);

        Assert.Empty(read.Unread);
        Assert.Equal(
        [
            new("t0", Way.Text, Sent, false, "Items reported", null, Delivery.Taken),
            new("e0", Way.Email, Sent.AddMinutes(1), false, null, "Items reported", Delivery.Taken),   // its subject says enough
            new("e1", Way.Email, Sent.AddMinutes(3), true, "Go ahead.", "Re: Items", null),
            new("t1", Way.Text, Sent.AddMinutes(5), true, "Thursday?", null, null),
            new("t2", Way.Text, Sent.AddMinutes(6), false, "Yes", null, Delivery.Refused),
            new("c1", Way.Call, Sent.AddMinutes(7), true, "They asked about Thursday.", null, null, new CallEnded(CallEnd.Answered, 185)),
        ], read.Said);
    }

    [Fact]
    public async Task What_cannot_be_read_is_named_and_the_rest_still_shows()
    {
        string text = Item("t1", "text", "inbound", 5);
        using var comms = new Service { ["channel=text"] = Page(text), ["/v1/communications/t1"] = One(text, new { body = "Hi" }), ["channel=call"] = Page() };
        var read = await comms.Talk().Read(To, Sent, default);
        Assert.Equal([Way.Email], read.Unread);
        Assert.Equal("Hi", Assert.Single(read.Said).Text);
    }

    [Fact]
    public async Task Without_a_phone_number_only_email_is_asked_for()
    {
        using var comms = new Service { ["channel=email"] = Page() };
        Assert.Empty((await comms.Talk().Read(new("pat@example.com"), Sent, default)).Unread);
        Assert.Single(comms.Asked);
        Assert.Null(await comms.Talk().LastReply(new("pat@example.com"), Way.Text, Sent, default));
        Assert.Single(comms.Asked);
    }

    [Fact]
    public async Task The_latest_reply_is_asked_for_by_itself_and_a_failure_is_not_silence()
    {
        using var comms = new Service { ["channel=text&direction=inbound"] = Page(Item("t1", "text", "inbound", 5)), ["channel=call&direction=inbound"] = Page() };
        Assert.Equal(new Reply("t1", Sent.AddMinutes(5), null), await comms.Talk().LastReply(To, Way.Text, Sent, default));
        Assert.Contains("limit=1", comms.Asked[0].Path);
        Assert.Null(await comms.Talk().LastReply(To, Way.Call, Sent, default));
        await Assert.ThrowsAsync<HttpRequestException>(() => comms.Talk().LastReply(To, Way.Email, Sent, default));
    }

    [Fact]
    public async Task A_text_goes_as_typed_under_its_own_key()
    {
        var id = Guid.NewGuid();
        using var comms = new Service { ["/v1/texts"] = "{}" };
        Assert.Equal(Delivery.Taken, await comms.Talk().Write(id, Way.Text, "(912) 555-0142", "Thursday & Friday", null, default));
        var (_, key, body) = Assert.Single(comms.Asked);
        Assert.Equal(($"{id}-message", "Thursday & Friday", "transactional", "follow_up_message"), (key, body.GetProperty("body").GetString(), body.GetProperty("purpose").GetString(), body.GetProperty("reason").GetString()));
    }

    [Theory]
    [InlineData("Question", "Re: Question")]
    [InlineData("RE: Question", "RE: Question")]
    [InlineData("", "About your pool service")]
    public async Task An_email_answers_the_one_it_is_given_in_its_thread(string subject, string expected)
    {
        using var comms = new Service { ["/v1/emails"] = "{}" };
        var answered = Guid.NewGuid();
        await comms.Talk().Write(Guid.NewGuid(), Way.Email, "pat@example.com", "Yes <b>\n\nThanks", new($"{answered}", Sent, subject), default);
        var body = Assert.Single(comms.Asked).Body;
        Assert.Equal((expected, $"{answered}", "<p>Yes &lt;b&gt;</p><p>Thanks</p>", "Yes <b>\n\nThanks"),
            (body.GetProperty("subject").GetString(), body.GetProperty("inReplyTo").GetString(), body.GetProperty("html").GetString(), body.GetProperty("text").GetString()));
    }

    [Fact]
    public async Task An_email_with_none_before_it_says_what_it_is_about()
    {
        using var comms = new Service { ["/v1/emails"] = "{}" };
        await comms.Talk().Write(Guid.NewGuid(), Way.Email, "pat@example.com", "Hi", null, default);
        var body = Assert.Single(comms.Asked).Body;
        Assert.Equal("About your pool service", body.GetProperty("subject").GetString());
        Assert.False(body.TryGetProperty("inReplyTo", out _));
    }

    [Theory]
    [InlineData(503, """{"status":"unconfirmed"}""", Delivery.Unsure)]
    [InlineData(422, """{"status":"failed"}""", Delivery.Refused)]
    [InlineData(422, """{"code":"idempotency_mismatch"}""", Delivery.Unsure)]
    [InlineData(500, "{}", null)]
    public async Task How_a_text_ended_is_told_and_one_that_did_not_get_there_can_be_repeated(int status, string said, Delivery? expected)
    {
        using var comms = new Service { ["/v1/texts"] = said };
        comms.Status = (HttpStatusCode)status;
        var write = () => comms.Talk().Write(Guid.NewGuid(), Way.Text, "(912) 555-0142", "Hi", null, default);
        if (expected is null) await Assert.ThrowsAsync<NotSentYet>(write);
        else Assert.Equal(expected, await write());
    }

    [Theory]
    [InlineData("Yes please\n\nSent from my iPhone\n\n> On Dec 29, 2026, at 10:00 AM, Jeff's Pool <b@example.com> wrote:\n> \n> Items", null, "Yes please\n\nSent from my iPhone")]
    [InlineData("Yes\r\n\r\n________________________________\r\nFrom: Jeff's Pool\r\nSent: Tuesday", null, "Yes")]
    [InlineData("Yes\n\n-----Original Message-----\nFrom: us", null, "Yes")]
    [InlineData("Yes\n\nOn Wed, Dec 30, 2026 at 1:00 PM Jeff's Pool <b@example.com>\nwrote:\n> Items", null, "Yes")]
    [InlineData("On Thursday I wrote:\nnothing", null, "On Thursday I wrote:\nnothing")]
    [InlineData("> only a quote", null, "> only a quote")]
    [InlineData(null, "<style>p{}</style><p>Yes &amp; no</p><p>Pat</p><blockquote>Items</blockquote>", "Yes & no\nPat")]
    [InlineData(null, null, null)]
    public void An_email_reads_without_what_it_quotes(string? text, string? html, string? expected) => Assert.Equal(expected, EmailWords.In(text, html));

    /// <summary>Answers each address that contains one of its keys, whole ones first, and nothing else.</summary>
    private sealed class Service : HttpMessageHandler, System.Collections.IEnumerable
    {
        private readonly Dictionary<string, string> _answers = [];
        public string this[string path] { set => _answers[path] = value; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public List<(string Path, string Key, JsonElement Body)> Asked { get; } = [];
        public CommsTalk Talk() => new(new HttpClient(this) { BaseAddress = new("https://service.test") });
        public System.Collections.IEnumerator GetEnumerator() => _answers.GetEnumerator();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var path = request.RequestUri!.PathAndQuery;
            var body = request.Content is null ? default : JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancel)).RootElement;
            lock (Asked) Asked.Add((path, request.Headers.TryGetValues("Idempotency-Key", out var keys) ? keys.Single() : "", body));
            return _answers.TryGetValue(path, out var whole) || _answers.FirstOrDefault(a => path.Contains(a.Key)) is { Value: { } some } && (whole = some) is not null
                ? new(Status) { Content = new StringContent(whole, Encoding.UTF8, "application/json") } : new(HttpStatusCode.BadGateway);
        }
    }
}
