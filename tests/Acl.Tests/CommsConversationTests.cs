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

    private static readonly Guid Notice = Guid.NewGuid(), Written = Guid.NewGuid(), Other = Guid.NewGuid();
    private const string NoticeHtml = "<div style=\"display:none;max-height:0\">Preview</div><p>All of the notice</p>";
    private static readonly Guid[] Ours = [Notice, Written];

    private static string Mail(string id, string thread, int minute, string direction = "inbound", string? reason = null, string kind = "follow_up_sent", Guid? about = null, string subject = "Re: Items", string to = "Pat@example.com") =>
        JsonSerializer.Serialize(new { id, channel = "email", direction, status = "sent", reason, caller = reason is null ? null : "followups", subject, to, threadId = thread,
            occurredAt = Sent.AddMinutes(minute), references = about is { } it ? new[] { new { kind, id = $"{it}" } } : [] });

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
            typed = Item("t2", "text", "outbound", 6, "failed"), email = Mail("e1", "e0", 3),
            notice = Mail("e0", "e0", 1, "outbound", "follow_up_sent", about: Notice, subject: "Items reported"), call = Item("c1", "call", "inbound", 7, "answered", seconds: 185), ringing = Item("c2", "call", "outbound", 8, "sent");
        using var comms = new Service
        {
            ["/v1/communications?phone=%28912%29%20555-0142&channel=text&since=2026-12-29T15%3A00%3A00.0000000%2B00%3A00&limit=20"] = Page(typed, text, ours),
            [$"/v1/communications?reference=follow_up_sent%3A{Notice}&channel=email&since=2026-12-29T15%3A00%3A00.0000000%2B00%3A00&limit=20"] = Page(notice),
            ["/v1/communications?thread=e0&channel=email&since=2026-12-29T15%3A00%3A00.0000000%2B00%3A00&limit=20"] = Page(email, notice),
            ["reference="] = Page(),
            ["/v1/communications?phone=%28912%29%20555-0142&channel=call&since=2026-12-29T15%3A00%3A00.0000000%2B00%3A00&limit=20"] = Page(ringing, call),
            ["/v1/communications/e0"] = One(notice, new { html = NoticeHtml }),
            ["/v1/communications/t0"] = One(ours, new { body = "Items reported" }),
            ["/v1/communications/t1"] = One(text, new { body = "Thursday?" }),
            ["/v1/communications/t2"] = One(typed, new { body = "Yes" }),
            ["/v1/communications/e1"] = One(email, new { text = "Go ahead.\n\nOn Tue, Dec 29, 2026 at 10:00 AM Jeff's Pool\n<billing@example.com> wrote:\n> Items reported", html = "<p>Go ahead.</p>" }),
            ["/v1/communications/c1"] = One(call, new { digest = new { summary = "They asked about Thursday." } }),
        };

        var read = await comms.Talk().Read(To, Sent, Ours, default);

        Assert.Empty(read.Unread);
        Assert.Equal(
        [
            new("t0", Way.Text, Sent, false, "Items reported", null, Delivery.Taken),
            new("e0", Way.Email, Sent.AddMinutes(1), false, "All of the notice", "Items reported", Delivery.Taken, Html: NoticeHtml),   // shown as the customer got it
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
        var read = await comms.Talk().Read(To, Sent, Ours, default);
        Assert.Equal([Way.Email], read.Unread);
        Assert.Equal("Hi", Assert.Single(read.Said).Text);
    }

    [Fact]
    public async Task Without_a_phone_number_only_email_is_asked_for()
    {
        using var comms = new Service { ["channel=email"] = Page() };
        Assert.Empty((await comms.Talk().Read(new("pat@example.com"), Sent, Ours, default)).Unread);
        Assert.All(comms.Asked, a => Assert.Contains("channel=email", a.Path));
        var asked = comms.Asked.Count;
        Assert.Null(await comms.Talk().LastReply(new("pat@example.com"), Way.Text, Sent, Ours, default));
        Assert.Equal(asked, comms.Asked.Count);
    }

    [Fact]
    public async Task The_latest_reply_is_asked_for_by_itself_and_a_failure_is_not_silence()
    {
        using var comms = new Service { ["channel=text&direction=inbound"] = Page(Item("t1", "text", "inbound", 5)), ["channel=call&direction=inbound"] = Page() };
        Assert.Equal(new Reply("t1", Sent.AddMinutes(5), null), await comms.Talk().LastReply(To, Way.Text, Sent, Ours, default));
        Assert.Contains("limit=1", comms.Asked[0].Path);
        Assert.Null(await comms.Talk().LastReply(To, Way.Call, Sent, Ours, default));
        await Assert.ThrowsAsync<HttpRequestException>(() => comms.Talk().LastReply(To, Way.Email, Sent, Ours, default));
    }

    /// <summary>The follow-up went out as "mine", and the office wrote "wrote" from it by itself.</summary>
    private static Service Threads(string[] mine, string[] wrote)
    {
        string notice = Mail("mine", "mine", 0, "outbound", "follow_up_sent", about: Notice, subject: "Items"), message = Mail("wrote", "wrote", 2, "outbound", "follow_up_message", "follow_up_message", Written);
        var comms = new Service
        {
            [$"reference=follow_up_sent%3A{Notice}"] = Page(Mail("told", "told", 1, "outbound", "follow_up_not_sent", about: Notice, to: "office@example.com"), notice),
            [$"reference=follow_up_message%3A{Written}"] = Page(message),
            ["reference="] = Page(),
            ["thread=mine&channel=email&direction=inbound"] = Page([.. mine.Where(m => m.Contains("inbound"))]),
            ["thread=wrote&channel=email&direction=inbound"] = Page([.. wrote.Where(m => m.Contains("inbound"))]),
            ["thread=mine"] = Page([.. mine, notice]),
            ["thread=wrote"] = Page([.. wrote, message]),
            // Mail about something else, with the customer's address on it
            ["email="] = Page(Mail("voicemail", "voicemail", 9), Mail("new", "new", 8)),
        };
        foreach (var id in (string[])["mine", "wrote", "r-mine", "r-wrote", "typed", "passed-on"]) comms[$"/v1/communications/{id}"] = One(Mail(id, "", 0), new { text = id });
        return comms;
    }

    [Fact]
    public async Task Only_emails_in_the_follow_ups_own_threads_show()
    {
        using var comms = Threads([Mail("passed-on", "mine", 6, "outbound", to: "coworker@example.com"), Mail("typed", "mine", 5, "outbound"), Mail("r-mine", "mine", 3)], [Mail("r-wrote", "wrote", 4)]);
        var read = await comms.Talk().Read(new("pat@example.com"), Sent, Ours, default);
        Assert.Empty(read.Unread);
        Assert.Equal(["mine", "wrote", "r-mine", "r-wrote", "typed"], read.Said.Select(m => m.Id));
    }

    [Fact]
    public async Task Only_an_email_in_its_own_threads_is_a_reply()
    {
        using var comms = Threads([Mail("r-mine", "mine", 3)], [Mail("r-wrote", "wrote", 4)]);
        Assert.Equal("r-wrote", (await comms.Talk().LastReply(To, Way.Email, Sent, Ours, default))!.Id);
        using var quiet = Threads([], []);
        Assert.Null(await quiet.Talk().LastReply(To, Way.Email, Sent, Ours, default));
    }

    [Fact]
    public async Task An_email_goes_under_the_customers_latest_or_else_the_notice()
    {
        using var replied = Threads([Mail("r-mine", "mine", 3)], []);
        Assert.Equal("r-mine", (await replied.Talk().EmailToAnswer(To, Sent, Ours, default))!.Id);
        using var quiet = Threads([], []);
        Assert.Equal(new Reply("mine", Sent, "Items"), await quiet.Talk().EmailToAnswer(To, Sent, Ours, default));
        Assert.Null(await quiet.Talk().EmailToAnswer(To, Sent, [Other], default));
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
