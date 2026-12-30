using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Application.Ports;
using Domain.FollowUps;

namespace Acl.Ion;

/// <summary>Recurring tasks and their notes, from ionservice (its docs/client-guide.md).</summary>
/// <param name="ionservice">Has its address and this app's key.</param>
/// <param name="edits">The same, but waits longer: ION's own screens do the work while it waits.</param>
public sealed partial class IonTasks(HttpClient ionservice, HttpClient edits, TimeProvider clock) : ITasks
{
    public async Task<IReadOnlyList<ListedTask>> Find(Customer customer, CancellationToken cancel)
    {
        var today = FollowUp.OfficeDay(clock.GetUtcNow());
        return [.. (await Read(customer, cancel)).Where(r => r.Provenance.DeletedAt is null && (r.Task.EndsOn is not { } ends || ends >= today))
            .Select(r => new ListedTask(new("ION", "task", r.Task.TaskId), IonVisits.Sentence(r.Service?.Label) is { Length: > 0 } work ? work : "Task", Repeats(r.Task),
                string.Join(", ", (r.Technicians ?? []).Select(t => IonVisits.Person(t.Label)).Distinct()), Lines(r.Task.Note)))];
    }

    public async Task<Made> ReplaceNote(Guid key, Customer customer, TaskNoteInput change, CancellationToken cancel)
    {
        var row = (await Read(customer, cancel)).FirstOrDefault(r => r.Task.TaskId == change.Task.Id);
        if (row is null || row.Provenance.DeletedAt is not null) return new(null, "The task isn't in ION any more. Pick another.");
        var now = Lines(row.Task.Note);
        if (now == Lines(change.Note)) return new(change.Task, null);   // an earlier try did it
        if (now != Lines(change.Was)) return new(null, "Someone changed the note in ION since it was opened. Open it again.");
        var refused = await IonWrite.Change(edits, HttpMethod.Patch, $"v2/customers/{Uri.EscapeDataString(customer.Id)}/tasks/{Uri.EscapeDataString(row.Task.TaskId)}",
            key, row.Provenance.Version, new { change.Note }, cancel);
        return new(refused is null ? change.Task : null, refused);
    }

    private async Task<IReadOnlyList<Row>> Read(Customer customer, CancellationToken cancel)
    {
        try
        {
            using var answer = await ionservice.GetAsync($"v2/customers/{Uri.EscapeDataString(customer.Id)}/tasks", cancel);
            if (answer.StatusCode == HttpStatusCode.NotFound) return [];   // ION has no such customer
            answer.EnsureSuccessStatusCode();
            return (await answer.Content.ReadFromJsonAsync<Page>(cancel))?.Items ?? [];
        }
        catch (Exception failed) when (failed is HttpRequestException or JsonException || (failed is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            throw new CantLookUp("Tasks", failed);
        }
    }

    /// <summary>The note as a browser gives it back, so the two can be compared.</summary>
    private static string Lines(string? note) => (note ?? "").ReplaceLineEndings("\n").Trim();

    /// <summary>Every4Weeks reads as every 4 weeks. A task for one day repeats on paper only.</summary>
    private static string Repeats(RecurringTask task) => task switch
    {
        { StartsOn: { } on } when on == task.EndsOn => "One time",
        { Repeat: "BiWeekly" } => "Every 2 weeks",
        { Repeat: { } repeat } => IonVisits.Sentence(Words().Replace(repeat, " $1")),
        _ => "",
    };

    [GeneratedRegex("((?<=[a-z])[A-Z0-9]|(?<=[0-9])[A-Z])")]
    private static partial Regex Words();

    // ---- ionservice's words ----------------------------------------------------------------------------------------

    private sealed record Page(IReadOnlyList<Row> Items);
    private sealed record Row(RecurringTask Task, Labelled? Service, IReadOnlyList<Labelled>? Technicians, Provenance Provenance);
    private sealed record RecurringTask(string TaskId, DateOnly? StartsOn, DateOnly? EndsOn, string? Repeat, string? Note);
    private sealed record Labelled(string? Label);
    private sealed record Provenance(int Version, DateTimeOffset? DeletedAt);
}
