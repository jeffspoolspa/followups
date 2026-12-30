using Domain.Catalogs;
using Domain.Events;

namespace Domain.FollowUps;

/// <summary>One catalog issue found on one visit, or one the catalog didn't have. Changed only through its follow-up.</summary>
public sealed class Issue
{
    private readonly List<IssueEvent> _history = [];

    internal Issue(ReportedIssue reported) => (Entry, Other, Note, Photos) = (reported.Entry, reported.Other, reported.Note, reported.Photos);

    public Guid Id { get; private init; } = Guid.CreateVersion7();

    /// <summary>Empty when the technician picked Other, until the office links it to the catalog.</summary>
    public CatalogIssue? Entry { get; internal set; }

    /// <summary>What the technician called it when they picked Other. Empty for an issue picked from the catalog.</summary>
    public Other? Other { get; }
    public string Name => Entry?.Name ?? Other!.Label;

    /// <summary>The technician's own words about this issue.</summary>
    public string Note { get; }
    public IReadOnlyList<Photo> Photos { get; }
    public IssueStatus Status { get; internal set; } = IssueStatus.ToReview;

    /// <summary>What the lookup returned, best first.</summary>
    public IReadOnlyList<CatalogAction> Matched { get; internal set; } = [];

    /// <summary>At most one, and issues can share it: one salt cell clean, two issues.</summary>
    public Action? Action { get; internal set; }

    /// <summary>How it ended. Empty while it is open.</summary>
    public Resolution? Resolution { get; internal set; }

    /// <summary>Only ever added to, and moves with the issue on a split.</summary>
    public IReadOnlyList<IssueEvent> History => _history;

    /// <summary>As the store saved it. Its follow-up gives it its history.</summary>
    public static Issue Restore(Guid id, ReportedIssue reported, IssueStatus status, IReadOnlyList<CatalogAction> matched, Action? action, Resolution? resolution) =>
        new(reported) { Id = id, Status = status, Matched = matched, Action = action, Resolution = resolution };

    /// <summary>To review with nothing matched, until the office adds an action for it in the catalog.</summary>
    public bool NeedsMatch => Status == IssueStatus.ToReview && Action is null && Entry is not null;

    /// <summary>To review and not in the catalog yet. Nothing can be proposed for it until the office links it.</summary>
    public bool NeedsLink => Status == IssueStatus.ToReview && Entry is null;

    /// <summary>The office is taking care of it, or did, without asking the customer.</summary>
    public bool Internal => _history.FindLast(e => e is IssueHandledInternally or EstimateApproved or ActionStarted or IssueReopened) is IssueHandledInternally;

    /// <summary>Someone was sent for it, so the office reads the log and decides. Not while the visit is still being added.</summary>
    public bool Visited => Status == IssueStatus.InProgress && !Internal && Action is { Estimate: null } && FollowUp.LastAbout(this) is not ActionStarted;

    /// <summary>It ended without going ahead, or the office took it on: dismissed, skipped, only on record, declined, or handled internally or visited and not done yet.</summary>
    public bool CanReopen => Status == IssueStatus.Resolved ? !Internal && (Action is null || Declined) : Status == IssueStatus.InProgress && (Internal || Visited);

    internal bool Declined => Action?.Estimate?.Outcome?.Answer == Answer.Denied;

    internal void Add(IssueEvent happened) => _history.Add(happened);
}

/// <summary>An issue as it was submitted.</summary>
/// <param name="Entry">Empty when the catalog doesn't have it. Then <paramref name="Other"/> says what it is.</param>
public sealed record ReportedIssue(CatalogIssue? Entry, string Note, IReadOnlyList<Photo> Photos, Other? Other = null);

/// <param name="Key">Where the photo store keeps it.</param>
public sealed record Photo(string Key);

/// <summary>In order, earliest first: a follow-up is at the earliest stage any of its issues is at.</summary>
public enum IssueStatus { ToReview, WaitingOnCustomer, InProgress, Resolved }

public enum Resolution { Fixed, CustomerHandling, NoActionNeeded, NotAnIssue, Skipped }
