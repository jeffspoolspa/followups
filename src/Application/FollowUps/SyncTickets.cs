using System.Text.Json.Serialization;
using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Until the technicians' form is live, brings in what the office still keeps in Airtable: tickets that are new, notes written since,
/// and tickets closed there. It only adds. What the office did here stands, and nothing goes back to Airtable.</summary>
public sealed class SyncTickets(IFollowUps followUps, ICatalogs catalogs)
{
    /// <summary>Running the same tickets again changes nothing. One that can't be brought in doesn't hold up the others.</summary>
    public async Task<Synced> Run(IReadOnlyList<Ticket> tickets, Stamp stamp, CancellationToken cancel = default)
    {
        var catalog = (await catalogs.Get(cancel)).Issues;
        var known = await followUps.Known([.. tickets.Select(t => t.Id)], cancel);
        var (added, changed, problems) = (0, 0, new List<Problem>());
        foreach (var ticket in tickets.OrderBy(t => t.ReportedAt))
        {
            try
            {
                if (!known.Contains(ticket.Id))
                {
                    if (ticket.Closed is not null) continue;   // it was over before it got here
                    var issue = new ReportedIssue(null, ticket.Note, [.. ticket.Photos.Select(p => new Photo(p))], catalog.Other(ticket.Label, null, null));
                    var submitted = FollowUp.Submit(ticket.Customer, null, ticket.Technician, ticket.EquipmentOff, [issue], new Stamp(ticket.Technician ?? stamp.By, ticket.ReportedAt), ticket.Id);
                    AddNotes(submitted, ticket);
                    await followUps.Save([submitted], cancel);
                    added++;
                    continue;
                }
                var followUp = await followUps.Get(ticket.Id, cancel);
                var before = followUp.History.Count;
                AddNotes(followUp, ticket);
                if (ticket.Closed is { } closed) Close(followUp, closed, stamp);
                if (followUp.History.Count == before) continue;
                await followUps.Save([followUp], cancel);
                changed++;
            }
            catch (Exception e) when (e is RuleBroken or FollowUpMoved) { problems.Add(new(ticket.Id, e.Message)); }   // the next run tries again
        }
        return new(added, changed, problems);
    }

    private static void AddNotes(FollowUp followUp, Ticket ticket)
    {
        var has = Written(followUp);
        foreach (var note in ticket.Notes)
            if (note.Text.Trim() is { Length: > 0 } text && has.Add(text)) followUp.AddNote(text, new Stamp(note.By, note.At));
    }

    /// <summary>The note says it was closed there, and is written once, so an issue the office reopens here stays open.
    /// Issues move only if nobody has worked on the follow-up here.</summary>
    private static void Close(FollowUp followUp, Closed closed, Stamp stamp)
    {
        if (!Written(followUp).Add(Marked(closed))) return;
        followUp.AddNote(Marked(closed), stamp);
        if (followUp.Sent || followUp.Actions.Any(a => a.Link is not null || a.Estimate is { Edited: true } or { Outcome: not null })) return;
        if (followUp.Issues.Where(i => i.Status == IssueStatus.ToReview).ToList() is { Count: > 0 } open) followUp.HandleInternally(open, stamp);
        if (closed == Closed.Done)
            foreach (var issue in followUp.Issues.Where(i => i is { Status: IssueStatus.InProgress, Internal: true }))
                if (issue.Status == IssueStatus.InProgress) followUp.MarkDone(issue, stamp);   // one sharing its action may have finished it
    }

    private static string Marked(Closed closed) => $"Marked {closed} in Airtable.";

    private static HashSet<string> Written(FollowUp followUp) => [.. followUp.History.OfType<NoteAdded>().Select(n => n.Text)];
}

/// <param name="Id">Always the same for the same ticket, so it can't come in twice.</param>
/// <param name="Label">Airtable's issue. The office links it to the catalog, as with Other.</param>
/// <param name="Photos">Where the photo store keeps them.</param>
/// <param name="Closed">Empty while it is open there.</param>
public sealed record Ticket(Guid Id, Customer Customer, string? Technician, DateTimeOffset ReportedAt, bool EquipmentOff, string Label, string Note,
    IReadOnlyList<string> Photos, IReadOnlyList<Ticket.OfficeNote> Notes, Closed? Closed = null)
{
    public sealed record OfficeNote(string By, DateTimeOffset At, string Text);
}

/// <summary>The two ways a ticket is over in Airtable. Scheduled work is still to be done, so here it is in progress.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Closed>))]
public enum Closed { Scheduled, Done }

public sealed record Synced(int Added, int Changed, IReadOnlyList<Problem> Problems);
public sealed record Problem(Guid Id, string Why);
