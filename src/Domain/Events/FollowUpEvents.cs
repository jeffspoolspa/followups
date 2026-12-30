using Domain.FollowUps;

namespace Domain.Events;

/// <summary>To the submission as a whole.</summary>
public abstract record FollowUpEvent(Guid FollowUpId, Stamp Stamp) : DomainEvent(Stamp);

public sealed record FollowUpSubmitted(Guid FollowUpId, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>Kept on both follow-ups.</summary>
public sealed record FollowUpSplit(Guid FollowUpId, Guid NewFollowUpId, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

public sealed record FollowUpSent(Guid FollowUpId, SendTo To, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>Someone confirmed which visit it came from.</summary>
public sealed record VisitLinked(Guid FollowUpId, Visit Visit, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>What the office wrote down, such as a call with the customer. Changes nothing else.</summary>
public sealed record NoteAdded(Guid FollowUpId, string Text, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>The office wrote to the customer. The words stay in the system that sent it.</summary>
public sealed record MessageWritten(Guid FollowUpId, Guid MessageId, Way Way, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>Its last open issue was resolved.</summary>
public sealed record FollowUpResolved(Guid FollowUpId, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);
