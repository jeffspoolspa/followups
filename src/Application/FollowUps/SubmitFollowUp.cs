using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>A technician submits a visit's issues, or the office adds one. ProposeActions starts from it.</summary>
public sealed class SubmitFollowUp(IFollowUps followUps, ICatalogs catalogs)
{
    public async Task<Guid> Run(Submission submission, Stamp stamp, CancellationToken cancel = default)
    {
        if (submission.Id is { } sent && (await followUps.Known([sent], cancel)).Contains(sent)) return sent;
        var catalog = (await catalogs.Get(cancel)).Issues;
        var choices = catalog.Choices;
        var reported = submission.Issues.Select(i => i.CatalogIssueId is null ? new ReportedIssue(null, i.Note, i.Photos, catalog.Other(i.Label ?? "", i.TypeId, i.SubtypeId)) : new(
            choices.FirstOrDefault(c => c.Id == i.CatalogIssueId) ?? throw new RuleBroken("One of those issues is no longer in the catalog."), i.Note, i.Photos));
        var followUp = FollowUp.Submit(submission.Customer, submission.Visit, submission.Technician, submission.EquipmentOff, [.. reported], stamp, submission.Id);
        await followUps.Save([followUp], cancel);
        return followUp.Id;
    }
}

/// <param name="Visit">Empty when it still has to be found. LinkVisit adds it then.</param>
/// <param name="Technician">Empty when the office adds it.</param>
/// <param name="Id">The technicians' form brings its own, so sending the same one again adds nothing.</param>
public sealed record Submission(Customer Customer, Visit? Visit, string? Technician, bool EquipmentOff, IReadOnlyList<Found> Issues, Guid? Id = null);

/// <param name="CatalogIssueId">Empty for Other. Then the label says what it is, and the type and subtype where it was picked, as far as the technician got.</param>
public sealed record Found(Guid? CatalogIssueId, string Note, IReadOnlyList<Photo> Photos, Guid? TypeId = null, Guid? SubtypeId = null, string? Label = null);
