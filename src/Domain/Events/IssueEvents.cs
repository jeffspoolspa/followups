using Domain.Catalogs;
using Domain.FollowUps;
using Action = Domain.FollowUps.Action;

namespace Domain.Events;

/// <summary>To one issue, or to every issue sharing the action or record. Kept on each of them.</summary>
public abstract record IssueEvent(IReadOnlyList<Issue> Issues, Stamp Stamp) : DomainEvent(Stamp);

public sealed record ActionProposed(IReadOnlyList<Issue> Issues, ProposedAction Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record EstimateFilledIn(IReadOnlyList<Issue> Issues, ProposedAction Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record ActionChanged(IReadOnlyList<Issue> Issues, ProposedAction? Was, ProposedAction Now, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record IssueChanged(IReadOnlyList<Issue> Issues, CatalogIssue Was, CatalogIssue Now, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>Starts CarryOutActions.</summary>
public sealed record ActionApproved(IReadOnlyList<Issue> Issues, Action Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record ActionDenied(IReadOnlyList<Issue> Issues, ProposedAction Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record RecordLinked(IReadOnlyList<Issue> Issues, LinkedRecord Link, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record ActionFinished(IReadOnlyList<Issue> Issues, Action Action, bool Cancelled, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record IssueResolved(IReadOnlyList<Issue> Issues, Resolution Resolution, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record IssueReopened(IReadOnlyList<Issue> Issues, Stamp Stamp) : IssueEvent(Issues, Stamp);
