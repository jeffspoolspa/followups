using Domain.FollowUps;

namespace Domain.Events;

/// <summary>To the submission as a whole.</summary>
public abstract record FollowUpEvent(FollowUp FollowUp, Stamp Stamp) : DomainEvent(Stamp);

public sealed record FollowUpSubmitted(FollowUp FollowUp, Stamp Stamp) : FollowUpEvent(FollowUp, Stamp);

/// <summary>Kept on both follow-ups.</summary>
public sealed record FollowUpSplit(FollowUp FollowUp, FollowUp NewFollowUp, Stamp Stamp) : FollowUpEvent(FollowUp, Stamp);

public sealed record FollowUpSent(FollowUp FollowUp, string To, Stamp Stamp) : FollowUpEvent(FollowUp, Stamp);

/// <summary>Its last open issue was resolved.</summary>
public sealed record FollowUpResolved(FollowUp FollowUp, Stamp Stamp) : FollowUpEvent(FollowUp, Stamp);
