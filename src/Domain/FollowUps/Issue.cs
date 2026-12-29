using Domain.Catalogs;
using Domain.Events;

namespace Domain.FollowUps;

/// <summary>One catalog issue found on one visit. Changed only through its follow-up.</summary>
public sealed class Issue
{
    private readonly List<LinkedRecord> _links = [];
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
    public ProposedAction? Proposed { get; internal set; }

    /// <summary>Set once that is approved, shared by the same issues.</summary>
    public Action? Action { get; internal set; }

    /// <summary>Its work order, return visit or payment.</summary>
    public IReadOnlyList<LinkedRecord> Links => _links;

    /// <summary>How it ended. Empty while it is open.</summary>
    public Resolution? Resolution { get; internal set; }

    /// <summary>Only ever added to, and moves with the issue on a split.</summary>
    public IReadOnlyList<IssueEvent> History => _history;

    internal void Add(IssueEvent happened) => _history.Add(happened);
    internal void Link(LinkedRecord link) => _links.Add(link);
    internal void Unlink(LinkedRecord link) => _links.Remove(link);
}

/// <summary>An issue as it was submitted.</summary>
public sealed record ReportedIssue(CatalogIssue Entry, string Note, IReadOnlyList<Photo> Photos);

/// <param name="Key">Where the photo store keeps it.</param>
public sealed record Photo(string Key);

/// <summary>A pointer only: the record itself lives in the other system. Issues combined on one work order hold the same one.</summary>
public sealed record LinkedRecord(string System, string Kind, string Id);

/// <summary>In order, earliest first: a follow-up is at the earliest stage any of its issues is at.</summary>
public enum IssueStatus { ToReview, WaitingOnCustomer, InProgress, Resolved }

public enum Resolution { Fixed, CustomerHandling, NoActionNeeded, NotAnIssue, ClosedByOffice }
