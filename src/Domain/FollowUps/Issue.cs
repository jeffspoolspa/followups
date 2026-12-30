using Domain.Catalogs;
using Domain.Events;

namespace Domain.FollowUps;

/// <summary>One catalog issue found on one visit, or one the catalog didn't have. Changed only through its follow-up.</summary>
public sealed class Issue
{
    private readonly List<IssueEvent> _history = [];

    internal Issue(ReportedIssue reported) => (Entry, Under, Note, Photos) = (reported.Entry, reported.Under, reported.Note, reported.Photos);

    public Guid Id { get; private init; } = Guid.CreateVersion7();

    /// <summary>Empty when the technician picked Other, until the office links it to the catalog.</summary>
    public CatalogIssue? Entry { get; internal set; }

    /// <summary>Where in the catalog the technician picked Other. Empty for an issue picked from it.</summary>
    public Place? Under { get; }
    public string Name => Entry?.Name ?? "Other";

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

    /// <summary>It was resolved without an answer: dismissed, or only kept on record.</summary>
    public bool CanReopen => Status == IssueStatus.Resolved && Action is null;

    internal void Add(IssueEvent happened) => _history.Add(happened);
}

/// <summary>An issue as it was submitted.</summary>
/// <param name="Entry">Empty when the catalog doesn't have it. Then <paramref name="Under"/> says how far into the catalog the technician got.</param>
public sealed record ReportedIssue(CatalogIssue? Entry, string Note, IReadOnlyList<Photo> Photos, Place? Under = null);

/// <param name="Key">Where the photo store keeps it.</param>
public sealed record Photo(string Key);

/// <summary>In order, earliest first: a follow-up is at the earliest stage any of its issues is at.</summary>
public enum IssueStatus { ToReview, WaitingOnCustomer, InProgress, Resolved }

public enum Resolution { Fixed, CustomerHandling, NoActionNeeded, NotAnIssue, ClosedByOffice }
