using Domain.Catalogs;
using Domain.FollowUps;
using Action = Domain.FollowUps.Action;

namespace Domain.Events;

/// <summary>To one issue, or to every issue sharing the action. Kept on each of them.</summary>
public abstract record IssueEvent(IReadOnlyList<Issue> Issues, Stamp Stamp) : DomainEvent(Stamp);

public sealed record ActionProposed(IReadOnlyList<Issue> Issues, Action Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record EstimateEdited(IReadOnlyList<Issue> Issues, Action Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record IssueChanged(IReadOnlyList<Issue> Issues, CatalogIssue Was, CatalogIssue Now, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The customer said yes, so the action goes ahead. Starts CarryOutActions, which turns the estimate into a work order.</summary>
/// <param name="Outcome">Kept here too, with what they were shown, because a declined one can be reopened and answered again.</param>
public sealed record EstimateApproved(IReadOnlyList<Issue> Issues, Action Action, Outcome Outcome, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <param name="Outcome">As above.</param>
public sealed record EstimateDenied(IReadOnlyList<Issue> Issues, Action Action, Outcome Outcome, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The office started an action that needs no estimate. Starts CarryOutActions, which creates its task.</summary>
public sealed record ActionStarted(IReadOnlyList<Issue> Issues, Action Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The office takes care of it without asking the customer, so it is left out of what they are sent.</summary>
public sealed record IssueHandledInternally(IReadOnlyList<Issue> Issues, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record RecordLinked(IReadOnlyList<Issue> Issues, Action Action, LinkedRecord Link, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record ActionFinished(IReadOnlyList<Issue> Issues, Action Action, bool Cancelled, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record IssueResolved(IReadOnlyList<Issue> Issues, Resolution Resolution, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record IssueReopened(IReadOnlyList<Issue> Issues, Stamp Stamp) : IssueEvent(Issues, Stamp);
