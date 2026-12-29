using Domain.Catalogs;
using Domain.Events;

namespace Domain.FollowUps;

/// <summary>One catalog issue found on one visit. Changed only through its follow-up.</summary>
public sealed class Issue
{
    private readonly List<IssueEvent> _history = [];

    internal Issue(ReportedIssue reported) => (Entry, Note, Photos) = (reported.Entry, reported.Note, reported.Photos);

    public Guid Id { get; } = Guid.CreateVersion7();
    public CatalogIssue Entry { get; internal set; }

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

    internal void Add(IssueEvent happened) => _history.Add(happened);
}

/// <summary>An issue as it was submitted.</summary>
public sealed record ReportedIssue(CatalogIssue Entry, string Note, IReadOnlyList<Photo> Photos);

/// <param name="Key">Where the photo store keeps it.</param>
public sealed record Photo(string Key);

/// <summary>In order, earliest first: a follow-up is at the earliest stage any of its issues is at.</summary>
public enum IssueStatus { ToReview, WaitingOnCustomer, InProgress, Resolved }

public enum Resolution { Fixed, CustomerHandling, NoActionNeeded, NotAnIssue, ClosedByOffice }
