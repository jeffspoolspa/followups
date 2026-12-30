using Domain;
using Domain.FollowUps;

namespace Application.Ports;

/// <summary>Looks visits up live in the system that has them. Nothing it returns is saved but the visit someone confirms.</summary>
public interface IVisits
{
    /// <summary>Throws <see cref="CantLookUp"/> if that system doesn't answer.</summary>
    Task<IReadOnlyList<FoundVisit>> Find(Customer customer, DateOnly from, DateOnly to, CancellationToken cancel);

    /// <summary>One for each pool or spa logged at the visit. Empty until the technician logs it. Throws <see cref="CantLookUp"/> too.</summary>
    Task<IReadOnlyList<VisitLog>> LogsOf(Customer customer, Visit visit, CancellationToken cancel);

    /// <summary>The same, for a visit made from a task on about this day.</summary>
    Task<IReadOnlyList<VisitLog>> LogsOf(Customer customer, LinkedRecord task, DateOnly day, CancellationToken cancel);

    /// <summary>Who can be sent on one. Throws <see cref="CantLookUp"/> too.</summary>
    Task<IReadOnlyList<Person>> Technicians(CancellationToken cancel);

    /// <summary>Puts a quality control visit on the technician's day, at no charge. Throws if it isn't known to be there yet, and repeating it is then safe.</summary>
    /// <param name="key">The same for every try, so it is never added twice.</param>
    Task<Made> Schedule(Guid key, Customer customer, QualityControlInput visit, CancellationToken cancel);

    /// <summary>Moves one visit to another day and technician. Refused if it was moved or logged since the office picked it. Throws and repeats like the above.</summary>
    Task<Made> Move(Guid key, Customer customer, RescheduleInput change, CancellationToken cancel);
}

/// <param name="Work">What it was for, such as pool maintenance or an estimate.</param>
/// <param name="Logged">A technician already filled in its log.</param>
public sealed record FoundVisit(Visit Visit, string Work, bool Logged = false);

/// <summary>What the technician recorded on one pool or spa.</summary>
/// <param name="NotDone">Why it couldn't be serviced, if it couldn't.</param>
public sealed record VisitLog(string Body, string Technician, TimeOnly? In, TimeOnly? Out, string? NotDone, string? Note,
    IReadOnlyList<Reading> Readings, IReadOnlyList<Used> Chemicals, IReadOnlyList<PhotoLink> Photos);

public sealed record Reading(string Label, string Value);
public sealed record Used(string Name, decimal Quantity);
public sealed record PhotoLink(string Url, string Thumbnail);

/// <summary>The other system didn't answer. Everything already saved still works.</summary>
public sealed class CantLookUp(string what, Exception? why = null) : Exception($"{what} can't be looked up right now. Try again in a minute.", why);
