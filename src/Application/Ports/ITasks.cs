using Domain;
using Domain.FollowUps;

namespace Application.Ports;

/// <summary>The standing jobs that make a customer's visits, in the system that has them. Read live and never saved.</summary>
public interface ITasks
{
    /// <summary>The ones that haven't ended. Throws <see cref="CantLookUp"/> if that system doesn't answer.</summary>
    Task<IReadOnlyList<ListedTask>> Find(Customer customer, CancellationToken cancel);

    /// <summary>Replaces the whole note. Refused if it isn't the one the office started from any more. Throws if it isn't known to be there yet, and repeating it is then safe.</summary>
    Task<Made> ReplaceNote(Guid key, Customer customer, TaskNoteInput change, CancellationToken cancel);
}

/// <param name="Work">What it is for, such as pool maintenance.</param>
/// <param name="Repeats">How often, in words.</param>
/// <param name="Note">The whole note, empty if there is none.</param>
public sealed record ListedTask(LinkedRecord Link, string Work, string Repeats, string Technician, string Note);
