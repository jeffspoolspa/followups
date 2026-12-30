using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;
using Domain.FollowUps;

namespace Acl.Comms;

/// <summary>Texts, emails and calls with a customer, through commsservice (its docs/api.md), which has everyone's.</summary>
/// <param name="commsservice">Has its address and this app's key.</param>
public sealed class CommsTalk(HttpClient commsservice) : ITalk
{
    /// <summary>Each way. The words are asked for one at a time.</summary>
    private const int Most = 20;

    private const string Notice = "follow_up_sent", Written = "follow_up_message";
    private static readonly string[] Ours = [Notice, Written];

    /// <summary>The office page waits 15 seconds.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(12);

    public async Task<Talk> Read(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Longest);
        var read = await Task.WhenAll(Enum.GetValues<Way>().Where(way => Party(with, way) is not null).Select(async way =>
        {
            try { return (Way: way, Got: ((IReadOnlyList<Message> Said, bool Cut)?)await Read(with, way, since, ours, limit.Token)); }
            catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException && !cancel.IsCancellationRequested) { return (way, null); }
        }));
        return new([.. read.SelectMany(r => r.Got?.Said ?? []).OrderBy(m => m.At)], [.. read.Where(r => r.Got is null).Select(r => r.Way)], read.Any(r => r.Got is { Cut: true }));
    }

    public async Task<Reply?> LastReply(SendTo with, Way way, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel)
    {
        if (Party(with, way) is not { } party) return null;
        var theirs = (await List(party, way, since, "direction=inbound&", way == Way.Email ? Most : 1, cancel)).Communications;
        return (await NotAnothers(theirs, ours, cancel)) is [var last, ..] ? Answerable(last) : null;
    }

    public async Task<Reply?> EmailToAnswer(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel)
    {
        if (await LastReply(with, Way.Email, since, ours, cancel) is { } last) return last;
        foreach (var sent in ours.Reverse())
        {
            // The office's own email about it has the same reference
            var about = await List($"reference={Uri.EscapeDataString($"{Notice}:{sent}")}", Way.Email, since, "", Most, cancel);
            if (about.Communications.FirstOrDefault(c => c.Reason == Notice) is { } notice) return Answerable(notice);
        }
        return null;
    }

    public async Task<Delivery> Write(Guid id, Way way, string to, string text, Reply? answers, CancellationToken cancel)
    {
        object[] about = [new { kind = Written, id = $"{id}" }];
        (string path, object message) = way == Way.Text
            ? ("v1/texts", (object)new { to, body = text, purpose = "transactional", reason = Written, references = about })
            : ("v1/emails", Email(to, text, answers, about));
        try { return await commsservice.Send(path, $"{id}-message", message, cancel); }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !cancel.IsCancellationRequested) { throw new NotSentYet(e); }
    }

    /// <summary>Mail apps keep it in the thread only when the subject is the same too.</summary>
    private static Dictionary<string, object> Email(string to, string text, Reply? answers, object[] about)
    {
        var subject = answers?.Subject is not { Length: > 0 } theirs ? "About your pool service" : theirs.StartsWith("Re:", StringComparison.OrdinalIgnoreCase) ? theirs : $"Re: {theirs}";
        var html = string.Concat(text.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => $"<p>{WebUtility.HtmlEncode(p).Replace("\n", "<br>")}</p>"));
        var email = new Dictionary<string, object> { ["to"] = to, ["subject"] = subject, ["html"] = html, ["text"] = text, ["purpose"] = "transactional", ["reason"] = Written, ["references"] = about };
        if (answers is not null) email["inReplyTo"] = answers.Id;
        return email;
    }

    // ---- Reading ---------------------------------------------------------------------------------------------------

    private static string? Party(SendTo with, Way way) => way == Way.Email
        ? with.Email is { } email ? $"email={Uri.EscapeDataString(email)}" : null
        : with.Phone is { } phone ? $"phone={Uri.EscapeDataString(phone)}" : null;

    private async Task<Page> List(string party, Way way, DateTimeOffset since, string also, int most, CancellationToken cancel) =>
        await commsservice.GetFromJsonAsync<Page>(
            $"v1/communications?{party}&channel={way.ToString().ToLowerInvariant()}&{also}since={Uri.EscapeDataString(since.ToString("O", CultureInfo.InvariantCulture))}&limit={most}", cancel)
        ?? throw new JsonException("commsservice sent an empty answer.");

    private async Task<(IReadOnlyList<Message>, bool)> Read(SendTo with, Way way, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel)
    {
        var page = await List(Party(with, way)!, way, since, "", Most, cancel);
        var shown = (await NotAnothers(page.Communications, ours, cancel)).Where(c => c.Direction == "inbound" || c.Caller is null || Ours.Contains(c.Reason));   // the rest are other apps' own
        if (way == Way.Call) shown = shown.Where(c => End(c) is not null);   // still ringing, or never rang
        return (await Task.WhenAll(shown.Select(c => Whole(c, way, cancel))), page.Next is not null);
    }

    /// <summary>Without the emails in another follow-up's thread. A thread's id is that of its first email, which says whose it is.</summary>
    private async Task<IReadOnlyList<Item>> NotAnothers(IReadOnlyList<Item> items, IReadOnlyCollection<Guid> ours, CancellationToken cancel)
    {
        var threads = items.Select(i => i.ThreadId).OfType<string>().Distinct();
        var others = (await Task.WhenAll(threads.Select(async thread => (Thread: thread, Others: Anothers(items.FirstOrDefault(i => i.Id == thread) ?? (await One(thread, cancel)).Communication, ours)))))
            .Where(t => t.Others).Select(t => t.Thread).ToHashSet();
        return [.. items.Where(i => i.ThreadId is null || !others.Contains(i.ThreadId))];
    }

    private static bool Anothers(Item first, IReadOnlyCollection<Guid> ours) =>
        Ours.Contains(first.Reason) && first.References?.Any(r => Ours.Contains(r.Kind) && Guid.TryParse(r.Id, out var id) && ours.Contains(id)) != true;

    private static Reply Answerable(Item item) => new(item.Id, item.OccurredAt, item.Subject);

    private async Task<Detail> One(string id, CancellationToken cancel) =>
        await commsservice.GetFromJsonAsync<Detail>($"v1/communications/{Uri.EscapeDataString(id)}", cancel) ?? throw new JsonException("commsservice sent an empty answer.");

    private async Task<Message> Whole(Item item, Way way, CancellationToken cancel)
    {
        var whole = await One(item.Id, cancel);
        var theirs = item.Direction == "inbound";
        var words = way switch
        {
            Way.Text => whole.Body,
            Way.Email when item.Reason == Notice => null,   // long, and its subject says what it is
            Way.Email => EmailWords.In(whole.Text, whole.Html),
            _ => whole.Digest?.Summary,
        };
        Delivery? went = theirs || way == Way.Call ? null : item.Status switch { "failed" => Delivery.Refused, "unconfirmed" => Delivery.Unsure, _ => Delivery.Taken };
        return new(item.Id, way, item.OccurredAt, theirs, words, item.Subject, went, End(item) is { } how ? new(how, item.DurationSeconds) : null);
    }

    private static CallEnd? End(Item item) => item.Status switch { "answered" => CallEnd.Answered, "missed" => CallEnd.Missed, "voicemail" => CallEnd.Voicemail, _ => null };

    private sealed record Page(IReadOnlyList<Item> Communications, string? Next);
    private sealed record Item(string Id, string Direction, string Status, string? Reason, string? Caller, string? Subject, DateTimeOffset OccurredAt, int? DurationSeconds,
        string? ThreadId = null, IReadOnlyList<About>? References = null);
    private sealed record About(string Kind, string Id);
    private sealed record Detail(Item Communication, string? Html, string? Text, string? Body, Digest? Digest);
    private sealed record Digest(string? Summary);
}
