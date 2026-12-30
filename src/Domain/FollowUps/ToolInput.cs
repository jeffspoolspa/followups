using Domain.Catalogs;
using static Domain.RuleBroken;

namespace Domain.FollowUps;

/// <summary>What the office gives to start an action, in the shape its tool needs. The customer isn't asked about any of these.</summary>
public abstract record ToolInput
{
    internal abstract Tool For { get; }

    /// <summary>Tidied, or refused with what is missing.</summary>
    internal abstract ToolInput Checked(DateOnly today);

    private protected static void NotPast(DateOnly date, DateOnly today) => Unless(date >= today, "Pick today or a later day.");
}

/// <summary>Sends someone on a visit of its own.</summary>
/// <param name="Check">What the technician is asked to look at.</param>
public sealed record QualityControlInput(DateOnly Date, Person Technician, string Check) : ToolInput
{
    internal override Tool For => Tool.CreateQualityControl;

    internal override ToolInput Checked(DateOnly today)
    {
        NotPast(Date, today);
        Unless(Check.Trim().Length > 0, "Say what the technician should check.");
        return this with { Check = Check.Trim() };
    }
}

/// <summary>Replaces the whole note on one of the customer's tasks.</summary>
/// <param name="Was">The note the office started from. If it is different by the time it is replaced, nothing is changed.</param>
/// <param name="Note">Empty takes the note off.</param>
public sealed record TaskNoteInput(LinkedRecord Task, string Was, string Note) : ToolInput
{
    internal override Tool For => Tool.UpdateTaskNotes;

    internal override ToolInput Checked(DateOnly today)
    {
        Unless(Note.Trim() != Was.Trim(), "Change the note first.");
        return this with { Note = Note.Trim() };
    }
}

/// <summary>Moves one visit that isn't logged yet. The task it came from stays as it is.</summary>
/// <param name="Visit">As it was when the office picked it.</param>
public sealed record RescheduleInput(Visit Visit, DateOnly Date, Person Technician) : ToolInput
{
    internal override Tool For => Tool.RescheduleVisit;

    internal override ToolInput Checked(DateOnly today)
    {
        NotPast(Date, today);
        return this;
    }
}
