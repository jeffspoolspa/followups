using Domain.FollowUps;

namespace Domain.Events;

/// <summary>To the submission as a whole.</summary>
public abstract record FollowUpEvent(Guid FollowUpId, Stamp Stamp) : DomainEvent(Stamp);

public sealed record FollowUpSubmitted(Guid FollowUpId, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>Kept on both follow-ups.</summary>
public sealed record FollowUpSplit(Guid FollowUpId, Guid NewFollowUpId, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

public sealed record FollowUpSent(Guid FollowUpId, string To, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>Someone confirmed which visit it came from.</summary>
public sealed record VisitLinked(Guid FollowUpId, Visit Visit, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>The office wants someone to look before deciding. Starts ScheduleQualityVisit, which adds it to the technician's day.</summary>
public sealed record QualityVisitAsked(Guid FollowUpId, DateOnly Date, Person Technician, string Check, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <param name="Asked">The id of the QualityVisitAsked it answers.</param>
public sealed record QualityVisitScheduled(Guid FollowUpId, Guid Asked, LinkedRecord Task, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>The other system refused it, so the office has to add it there or ask again.</summary>
public sealed record QualityVisitRefused(Guid FollowUpId, Guid Asked, string Why, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>What the office wrote down, such as a call with the customer. Changes nothing else.</summary>
public sealed record NoteAdded(Guid FollowUpId, string Text, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);

/// <summary>Its last open issue was resolved.</summary>
public sealed record FollowUpResolved(Guid FollowUpId, Stamp Stamp) : FollowUpEvent(FollowUpId, Stamp);
