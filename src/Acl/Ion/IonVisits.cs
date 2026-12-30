using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;
using Domain;
using Domain.FollowUps;

namespace Acl.Ion;

/// <summary>Visits and their logs, from ionservice (its docs/client-guide.md). A visit is ION's calendar entry.</summary>
/// <param name="ionservice">Has its address and this app's key.</param>
/// <param name="edits">The same, but waits longer: ION's own screens do the work while it waits.</param>
public sealed class IonVisits(HttpClient ionservice, HttpClient edits) : IVisits
{
    private const string Ion = "ION", CalendarEntry = "calendar entry", Task = "task", User = "user";

    /// <summary>A log is found by its day, which can be a little off the visit's when the visit was moved.</summary>
    private const int DaysAround = 7;

    /// <summary>A quality control visit is often moved to a later day.</summary>
    private const int DaysLate = 30;

    /// <summary>Maintenance, service and office.</summary>
    private static readonly string[] Crews = ["MNT-", "SVC-", "OFC-"];

    public async Task<IReadOnlyList<FoundVisit>> Find(Customer customer, DateOnly from, DateOnly to, CancellationToken cancel) =>
        [.. (await List<VisitRow>(customer, "visits", from, to, cancel)).Where(row => row.Visit.ScheduledDate is not null)
            .Select(row => new FoundVisit(new(new(Ion, CalendarEntry, row.Visit.CalendarId), row.Visit.ScheduledDate!.Value, Person(row.Visit.TechName)), Sentence(row.Visit.Service), row.Served))];

    public async Task<IReadOnlyList<VisitLog>> LogsOf(Customer customer, Visit visit, CancellationToken cancel) =>
        visit.Link is not { System: Ion, Kind: CalendarEntry } ? []
        : [.. (await List<LogRow>(customer, "logs", visit.Date.AddDays(-DaysAround), visit.Date.AddDays(DaysAround), cancel))
            .Where(row => row.Log.CalendarId == visit.Link.Id).Select(Shown)];

    public async Task<IReadOnlyList<VisitLog>> LogsOf(Customer customer, LinkedRecord task, DateOnly day, CancellationToken cancel)
    {
        if (task is not { System: Ion, Kind: Task }) return [];
        var (from, to) = (day.AddDays(-DaysAround), day.AddDays(DaysLate));
        var logs = List<LogRow>(customer, "logs", from, to, cancel);
        var its = (await List<VisitRow>(customer, "visits", from, to, cancel)).Where(row => row.TaskId == task.Id).Select(row => row.Visit.CalendarId).ToHashSet();
        return [.. (await logs).Where(row => row.Log.CalendarId is { } id && its.Contains(id)).Select(Shown)];
    }

    // ---- Quality control visits ------------------------------------------------------------------------------------

    /// <summary>ION's own ids: the service at no charge, and the log a technician fills in for it.</summary>
    private const string QualityControl = "1271674", QualityControlLog = "11395";

    public async Task<IReadOnlyList<Person>> Technicians(CancellationToken cancel) =>
        [.. (await Ask<UserRow>("v2/users?active=true", "Technicians", cancel)).Select(row => row.User).Where(u => Crew(u.Name) is not null)
            .Select(u => new Person(new(Ion, User, u.UserId), $"{Person(u.Name)} ({Crew(u.Name)})"))];

    /// <summary>A task that starts and ends on its one day, as the office makes them by hand. Nothing about it is sent to the customer.</summary>
    public async Task<Made> Schedule(Guid key, Customer customer, QualityControlInput visit, CancellationToken cancel)
    {
        var (id, refused) = await IonWrite.Post(ionservice, "v2/tasks", key, "The quality control visit", new
        {
            CustomerId = customer.Id, Cadence = "Weekly", Days = new[] { new { Day = visit.Date.DayOfWeek.ToString(), TechId = visit.Technician.Link.Id } },
            StartsOn = visit.Date, EndsOn = visit.Date, ServiceTypeId = QualityControl, ProfileId = QualityControlLog,
            InvoiceTypeId = "PerVisitItemizedListConsumables", InvoiceDateId = "LastDayOfMonth", Note = $"Quality Control Visit Due To: {visit.Check}",
            SendLog = false, SendConsumables = false, SendTechNote = false, SendFiles = false, ImageRequired = true,
        }, cancel);
        return new(id is null ? null : new(Ion, Task, id), refused);
    }

    /// <summary>ION's temporary reassignment: this visit alone moves, and keeps its calendar entry.</summary>
    public async Task<Made> Move(Guid key, Customer customer, RescheduleInput change, CancellationToken cancel)
    {
        var (was, now) = (change.Visit.Date, change.Date);
        var row = (await List<VisitRow>(customer, "visits", was < now ? was : now, was < now ? now : was, cancel)).FirstOrDefault(r => r.Visit.CalendarId == change.Visit.Link.Id);
        if (row is null) return new(null, "The visit isn't on that day in ION any more. Pick it again.");
        if (row.Visit.ScheduledDate == now && row.Visit.TechId == change.Technician.Link.Id) return new(change.Visit.Link, null);   // an earlier try did it
        if (row.Served) return new(null, "The visit was already logged, so it stays where it is.");
        if (row.Visit.ScheduledDate != was || Person(row.Visit.TechName) != change.Visit.Technician) return new(null, "The visit was moved in ION since it was picked. Pick it again.");
        var refused = await IonWrite.Change(edits, HttpMethod.Post, $"v2/customers/{Uri.EscapeDataString(customer.Id)}/visits/{Uri.EscapeDataString(row.Visit.CalendarId)}/reassign",
            key, row.Provenance.Version, new { TechId = change.Technician.Link.Id, Date = now }, cancel);
        return new(refused is null ? change.Visit.Link : null, refused);
    }

    private static VisitLog Shown(LogRow row) => new(
        Sentence(row.Log.BodyName), Person(row.Log.SubmitterName), row.Log.TimeIn, row.Log.TimeOut, Text(row.Log.FailureReasonName), Text(row.Log.Comment),
        [.. (row.Log.Readings ?? []).Where(r => Text(r.Value) is not null).Select(r => new Reading(Label(r.Label), r.Value!.Trim()))],
        [.. (row.Log.Consumables ?? []).Select(c => new Used(c.Description?.Trim() ?? "", c.Quantity))],
        [.. (row.Photos ?? []).Where(p => Web(p.Url)).Select(p => new PhotoLink(p.Url!, Web(p.ThumbnailUrl) ? p.ThumbnailUrl! : p.Url!))]);

    private Task<IReadOnlyList<T>> List<T>(Customer customer, string what, DateOnly from, DateOnly to, CancellationToken cancel) =>
        Ask<T>($"v2/customers/{Uri.EscapeDataString(customer.Id)}/{what}?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}", "Visits", cancel);

    private async Task<IReadOnlyList<T>> Ask<T>(string path, string what, CancellationToken cancel)
    {
        try
        {
            using var answer = await ionservice.GetAsync(path, cancel);
            if (answer.StatusCode == System.Net.HttpStatusCode.NotFound) return [];   // ION has no such customer
            answer.EnsureSuccessStatusCode();
            return (await answer.Content.ReadFromJsonAsync<Page<T>>(cancel))?.Items ?? [];
        }
        catch (Exception failed) when (failed is HttpRequestException or JsonException || (failed is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            throw new CantLookUp(what, failed);
        }
    }

    /// <summary>ION writes a technician as MNT-B AL, ALEX: office and initials, then the name.</summary>
    internal static string Person(string? name) =>
        name?.Split(',', 2, StringSplitOptions.TrimEntries) is [_, { Length: > 0 } first] && Crew(name) is not null
            ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(first.ToLowerInvariant()) : (name ?? "").Trim();   // not a person, such as EST, OUT (BWK)

    /// <summary>MNT-B, SVC-B or OFC-B, from the front of the name of anyone who has been sent on these. Null for anyone else.</summary>
    private static string? Crew(string? name) =>
        name?.Split(' ', 2) is [var crew, _] && name.Contains(',') && Crews.Any(c => crew.StartsWith(c, StringComparison.Ordinal)) ? crew : null;

    internal static string Sentence(string? words) => (words ?? "").Trim() is { Length: > 0 } w ? char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant() : "";

    /// <summary>Some labels are all in capitals, and the rest are as they should be, such as pH.</summary>
    private static string Label(string? label) => (label ?? "").Trim() is var l && l.Length > 3 && l == l.ToUpperInvariant() ? Sentence(l).Replace("psi", "PSI") : l;

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool Web(string? url) => url?.StartsWith("https://", StringComparison.Ordinal) == true;

    // ---- ionservice's words ----------------------------------------------------------------------------------------

    private sealed record Page<T>(IReadOnlyList<T> Items);

    private sealed record VisitRow(CalendarVisit Visit, string? TaskId, bool Served, Provenance Provenance);
    private sealed record Provenance(int Version);
    private sealed record UserRow(StaffUser User);
    private sealed record StaffUser(string UserId, string? Name);
    private sealed record CalendarVisit(string CalendarId, DateOnly? ScheduledDate, string? TechId, string? TechName, string? Service);

    private sealed record LogRow(ServiceLog Log, IReadOnlyList<Photo>? Photos);
    private sealed record ServiceLog(string? CalendarId, string? BodyName, string? SubmitterName, TimeOnly? TimeIn, TimeOnly? TimeOut, string? FailureReasonName,
        string? Comment, IReadOnlyList<Field>? Readings, IReadOnlyList<Consumable>? Consumables);
    private sealed record Field(string? Label, string? Value);
    private sealed record Consumable(string? Description, decimal Quantity);
    private sealed record Photo(string? Url, string? ThumbnailUrl);
}
