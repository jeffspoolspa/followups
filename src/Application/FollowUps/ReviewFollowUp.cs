using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The office goes through a follow-up that is to review. Each change is saved on its own.</summary>
public sealed class ReviewFollowUp(IFollowUps followUps, ICatalogs catalogs)
{
    /// <summary>Sets the right catalog issue. ProposeActions then gets it a new action.</summary>
    public async Task Correct(Opened opened, Guid issueId, Guid catalogIssueId, Stamp stamp, CancellationToken cancel = default)
    {
        var entry = (await catalogs.Get(cancel)).Issues.Issue(catalogIssueId);
        await Change(opened, f => f.CorrectIssue(f.Issue(issueId), entry, stamp), cancel);
    }

    public Task Dismiss(Opened opened, Guid issueId, Stamp stamp, CancellationToken cancel = default) =>
        Change(opened, f => f.DismissIssue(f.Issue(issueId), stamp), cancel);

    public Task Skip(Opened opened, IReadOnlyCollection<Guid> issueIds, Stamp stamp, CancellationToken cancel = default) =>
        Change(opened, f => f.SkipIssues([.. issueIds.Distinct().Select(f.Issue)], stamp), cancel);

    public Task HandleInternally(Opened opened, IReadOnlyCollection<Guid> issueIds, Stamp stamp, CancellationToken cancel = default) =>
        Change(opened, f => f.HandleInternally([.. issueIds.Distinct().Select(f.Issue)], stamp), cancel);

    public Task FinishInternally(Opened opened, Guid issueId, Stamp stamp, CancellationToken cancel = default) =>
        Change(opened, f => f.FinishInternally(f.Issue(issueId), stamp), cancel);

    public Task Reopen(Opened opened, Guid issueId, Stamp stamp, CancellationToken cancel = default) =>
        Change(opened, f => f.ReopenIssue(f.Issue(issueId), stamp), cancel);

    private async Task Change(Opened opened, Action<FollowUp> change, CancellationToken cancel)
    {
        var followUp = await opened.Get(followUps, cancel);
        change(followUp);
        await followUps.Save([followUp], cancel);
    }
}

/// <summary>A follow-up as the office was looking at it.</summary>
public sealed record Opened(Guid FollowUpId, int Version)
{
    internal async Task<FollowUp> Get(IFollowUps followUps, CancellationToken cancel)
    {
        var followUp = await followUps.Get(FollowUpId, cancel);
        FollowUpMoved.Check(followUp, Version);
        return followUp;
    }
}

internal static class On
{
    public static Issue Issue(this FollowUp followUp, Guid id) =>
        followUp.Issues.FirstOrDefault(i => i.Id == id) ?? throw new RuleBroken("That issue isn't on this follow-up.");
}
