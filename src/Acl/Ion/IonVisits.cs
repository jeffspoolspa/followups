using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;
using Domain.FollowUps;

namespace Acl.Ion;

/// <summary>Visits and their logs, from ionservice (its docs/client-guide.md). A visit is ION's calendar entry.</summary>
/// <param name="ionservice">Has its address and this app's key.</param>
public sealed class IonVisits(HttpClient ionservice) : IVisits
{
    private const string Ion = "ION", CalendarEntry = "calendar entry";

    /// <summary>A log is found by its day, which can be a little off the visit's when the visit was moved.</summary>
    private const int DaysAround = 7;

    public async Task<IReadOnlyList<FoundVisit>> Find(Customer customer, DateOnly from, DateOnly to, CancellationToken cancel) =>
        [.. (await List<VisitRow>(customer, "visits", from, to, cancel)).Select(row => row.Visit).Where(v => v.ScheduledDate is not null)
            .Select(v => new FoundVisit(new(new(Ion, CalendarEntry, v.CalendarId), v.ScheduledDate!.Value, Person(v.TechName)), Sentence(v.Service)))];

    public async Task<IReadOnlyList<VisitLog>> LogsOf(Customer customer, Visit visit, CancellationToken cancel) =>
        visit.Link is not { System: Ion, Kind: CalendarEntry } ? []
        : [.. (await List<LogRow>(customer, "logs", visit.Date.AddDays(-DaysAround), visit.Date.AddDays(DaysAround), cancel))
            .Where(row => row.Log.CalendarId == visit.Link.Id).Select(Shown)];

    private static VisitLog Shown(LogRow row) => new(
        Sentence(row.Log.BodyName), Person(row.Log.SubmitterName), row.Log.TimeIn, row.Log.TimeOut, Text(row.Log.FailureReasonName), Text(row.Log.Comment),
        [.. (row.Log.Readings ?? []).Where(r => Text(r.Value) is not null).Select(r => new Reading(Label(r.Label), r.Value!.Trim()))],
        [.. (row.Log.Consumables ?? []).Select(c => new Used(c.Description?.Trim() ?? "", c.Quantity))],
        [.. (row.Photos ?? []).Where(p => Web(p.Url)).Select(p => new PhotoLink(p.Url!, Web(p.ThumbnailUrl) ? p.ThumbnailUrl! : p.Url!))]);

    private async Task<IReadOnlyList<T>> List<T>(Customer customer, string what, DateOnly from, DateOnly to, CancellationToken cancel)
    {
        try
        {
            var path = $"v2/customers/{Uri.EscapeDataString(customer.Id)}/{what}?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}";
            using var answer = await ionservice.GetAsync(path, cancel);
            if (answer.StatusCode == System.Net.HttpStatusCode.NotFound) return [];   // ION has no such customer
            answer.EnsureSuccessStatusCode();
            return (await answer.Content.ReadFromJsonAsync<Page<T>>(cancel))?.Items ?? [];
        }
        catch (Exception failed) when (failed is HttpRequestException or JsonException || (failed is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            throw new CantLookUp("Visits", failed);
        }
    }

    /// <summary>ION writes a technician as MNT-B AL, ALEX: office and initials, then the name.</summary>
    private static string Person(string? name) =>
        name?.Split(',', 2, StringSplitOptions.TrimEntries) is [var crew, { Length: > 0 } first] && crew.StartsWith("MNT-", StringComparison.Ordinal)
            ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(first.ToLowerInvariant()) : (name ?? "").Trim();   // not a person, such as EST, OUT (BWK)

    private static string Sentence(string? words) => (words ?? "").Trim() is { Length: > 0 } w ? char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant() : "";

    /// <summary>Some labels are all in capitals, and the rest are as they should be, such as pH.</summary>
    private static string Label(string? label) => (label ?? "").Trim() is var l && l.Length > 3 && l == l.ToUpperInvariant() ? Sentence(l).Replace("psi", "PSI") : l;

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool Web(string? url) => url?.StartsWith("https://", StringComparison.Ordinal) == true;

    // ---- ionservice's words ----------------------------------------------------------------------------------------

    private sealed record Page<T>(IReadOnlyList<T> Items);

    private sealed record VisitRow(CalendarVisit Visit);
    private sealed record CalendarVisit(string CalendarId, DateOnly? ScheduledDate, string? TechName, string? Service);

    private sealed record LogRow(ServiceLog Log, IReadOnlyList<Photo>? Photos);
    private sealed record ServiceLog(string? CalendarId, string? BodyName, string? SubmitterName, TimeOnly? TimeIn, TimeOnly? TimeOut, string? FailureReasonName,
        string? Comment, IReadOnlyList<Field>? Readings, IReadOnlyList<Consumable>? Consumables);
    private sealed record Field(string? Label, string? Value);
    private sealed record Consumable(string? Description, decimal Quantity);
    private sealed record Photo(string? Url, string? ThumbnailUrl);
}
