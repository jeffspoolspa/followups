using Domain.Catalogs;
using Domain.FollowUps;
using Action = Domain.FollowUps.Action;

namespace Domain.Events;

/// <summary>To one issue, or to every issue sharing the action. Kept on each of them.</summary>
public abstract record IssueEvent(IReadOnlyList<Issue> Issues, Stamp Stamp) : DomainEvent(Stamp);

public sealed record ActionProposed(IReadOnlyList<Issue> Issues, Action Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record EstimateEdited(IReadOnlyList<Issue> Issues, Action Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <param name="Was">Empty when it wasn't in the catalog, so this links it.</param>
public sealed record IssueChanged(IReadOnlyList<Issue> Issues, CatalogIssue? Was, CatalogIssue Now, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The customer said yes, so the action goes ahead. Starts CarryOutActions, which makes its work order.</summary>
/// <param name="Outcome">Kept here too, with what they were shown, because a declined one can be reopened and answered again.</param>
public sealed record EstimateApproved(IReadOnlyList<Issue> Issues, Action Action, Outcome Outcome, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <param name="Outcome">As above.</param>
public sealed record EstimateDenied(IReadOnlyList<Issue> Issues, Action Action, Outcome Outcome, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The office started an action that needs no estimate. Starts CarryOutActions, which makes its task.</summary>
public sealed record ActionStarted(IReadOnlyList<Issue> Issues, Action Action, PlannedVisit Visit, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The office takes care of it without asking the customer, so it is left out of what they are sent.</summary>
public sealed record IssueHandledInternally(IReadOnlyList<Issue> Issues, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>Estimates or work orders in the other system that may already cover this estimate. Replaces what was found before, and is empty when that is gone.</summary>
public sealed record WorkOrdersFound(IReadOnlyList<Issue> Issues, Action Action, IReadOnlyList<LinkedRecord> Records, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The office looked, and none of these is for this estimate. They aren't brought up again.</summary>
public sealed record MatchesDismissed(IReadOnlyList<Issue> Issues, Action Action, IReadOnlyList<LinkedRecord> Records, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The office wants our estimate in the other system before the customer answers. Starts CarryOutActions.</summary>
public sealed record WorkOrderAsked(IReadOnlyList<Issue> Issues, Action Action, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The other system refused it, so the office makes it there and links it, or asks again.</summary>
public sealed record WorkOrderRefused(IReadOnlyList<Issue> Issues, Action Action, string Why, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record RecordLinked(IReadOnlyList<Issue> Issues, Action Action, LinkedRecord Link, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>The other system had sent the customer the linked estimate, so its issues wait on them.</summary>
/// <param name="Sent">The day it did.</param>
public sealed record LinkedEstimateSent(IReadOnlyList<Issue> Issues, Action Action, LinkedRecord Link, DateOnly Sent, Stamp Stamp) : IssueEvent(Issues, Stamp);

/// <summary>It was the wrong one.</summary>
public sealed record RecordUnlinked(IReadOnlyList<Issue> Issues, Action Action, LinkedRecord Link, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record ActionFinished(IReadOnlyList<Issue> Issues, Action Action, bool Cancelled, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record IssueResolved(IReadOnlyList<Issue> Issues, Resolution Resolution, Stamp Stamp) : IssueEvent(Issues, Stamp);

public sealed record IssueReopened(IReadOnlyList<Issue> Issues, Stamp Stamp) : IssueEvent(Issues, Stamp);
