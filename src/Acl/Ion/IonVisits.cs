using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;
using Domain;
using Domain.FollowUps;

namespace Acl.Ion;

/// <summary>Visits and their logs, from ionservice (its docs/client-guide.md). A visit is ION's calendar entry.</summary>
/// <param name="ionservice">Has its address and this app's key.</param>
public sealed class IonVisits(HttpClient ionservice) : IVisits
{
    private const string Ion = "ION", CalendarEntry = "calendar entry", Task = "task", User = "user";

    /// <summary>A log is found by its day, which can be a little off the visit's when the visit was moved.</summary>
    private const int DaysAround = 7;

    /// <summary>A quality control visit is often moved to a later day.</summary>
    private const int DaysLate = 30;

    /// <summary>Maintenance, service and office.</summary>
    private static readonly string[] Crews = ["MNT-", "SVC-", "OFC-"];

    public async Task<IReadOnlyList<FoundVisit>> Find(Customer customer, DateOnly from, DateOnly to, CancellationToken cancel) =>
        [.. (await List<VisitRow>(customer, "visits", from, to, cancel)).Select(row => row.Visit).Where(v => v.ScheduledDate is not null)
            .Select(v => new FoundVisit(new(new(Ion, CalendarEntry, v.CalendarId), v.ScheduledDate!.Value, Person(v.TechName)), Sentence(v.Service)))];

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
    public async Task<Scheduled> Schedule(Guid key, Customer customer, QualityVisit visit, CancellationToken cancel)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Post, "v2/tasks")
        {
            Content = JsonContent.Create(new
            {
                CustomerId = customer.Id, Cadence = "Weekly", Days = new[] { new { Day = visit.Date.DayOfWeek.ToString(), TechId = visit.Technician.Link.Id } },
                StartsOn = visit.Date, EndsOn = visit.Date, ServiceTypeId = QualityControl, ProfileId = QualityControlLog,
                InvoiceTypeId = "PerVisitItemizedListConsumables", InvoiceDateId = "LastDayOfMonth", Note = $"Quality Control Visit Due To: {visit.Check}",
                SendLog = false, SendConsumables = false, SendTechNote = false, SendFiles = false, ImageRequired = true,
            }),
            Headers = { { "Idempotency-Key", key.ToString() } },
        };
        using var answer = await ionservice.SendAsync(ask, cancel);
        if ((int)answer.StatusCode is 400 or 403 or 409 or 422) return new(null, "ION couldn't take it. Add it in ION.");
        answer.EnsureSuccessStatusCode();
        var write = await answer.Content.ReadFromJsonAsync<Write>(cancel);
        return write switch
        {
            { State: "Done", IonId: { Length: > 0 } id } => new(new(Ion, Task, id), null),
            { State: "Failed" } => new(null, Text(write.Error) ?? "ION refused it."),
            { State: "Unknown" } => new(null, "ION may have added it without answering. Look in ION before asking again."),
            _ => throw new HttpRequestException($"The quality control visit isn't in ION yet: {write?.Error ?? write?.State}"),   // asked again with the same key
        };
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
    private static string Person(string? name) =>
        name?.Split(',', 2, StringSplitOptions.TrimEntries) is [_, { Length: > 0 } first] && Crew(name) is not null
            ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(first.ToLowerInvariant()) : (name ?? "").Trim();   // not a person, such as EST, OUT (BWK)

    /// <summary>MNT-B, SVC-B or OFC-B, from the front of the name of anyone who has been sent on these. Null for anyone else.</summary>
    private static string? Crew(string? name) =>
        name?.Split(' ', 2) is [var crew, _] && name.Contains(',') && Crews.Any(c => crew.StartsWith(c, StringComparison.Ordinal)) ? crew : null;

    private static string Sentence(string? words) => (words ?? "").Trim() is { Length: > 0 } w ? char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant() : "";

    /// <summary>Some labels are all in capitals, and the rest are as they should be, such as pH.</summary>
    private static string Label(string? label) => (label ?? "").Trim() is var l && l.Length > 3 && l == l.ToUpperInvariant() ? Sentence(l).Replace("psi", "PSI") : l;

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool Web(string? url) => url?.StartsWith("https://", StringComparison.Ordinal) == true;

    // ---- ionservice's words ----------------------------------------------------------------------------------------

    private sealed record Page<T>(IReadOnlyList<T> Items);

    private sealed record VisitRow(CalendarVisit Visit, string? TaskId);
    private sealed record UserRow(StaffUser User);
    private sealed record StaffUser(string UserId, string? Name);
    private sealed record Write(string State, string? IonId, string? Error);
    private sealed record CalendarVisit(string CalendarId, DateOnly? ScheduledDate, string? TechName, string? Service);

    private sealed record LogRow(ServiceLog Log, IReadOnlyList<Photo>? Photos);
    private sealed record ServiceLog(string? CalendarId, string? BodyName, string? SubmitterName, TimeOnly? TimeIn, TimeOnly? TimeOut, string? FailureReasonName,
        string? Comment, IReadOnlyList<Field>? Readings, IReadOnlyList<Consumable>? Consumables);
    private sealed record Field(string? Label, string? Value);
    private sealed record Consumable(string? Description, decimal Quantity);
    private sealed record Photo(string? Url, string? ThumbnailUrl);
}
