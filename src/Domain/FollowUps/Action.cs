using Domain.Catalogs;

namespace Domain.FollowUps;

/// <summary>Work we have agreed to do. Made only from an approved proposed action, and its estimate no longer changes.</summary>
public sealed class Action
{
    internal Action(ProposedAction from) => From = from;

    public Guid Id { get; } = Guid.CreateVersion7();

    /// <summary>What was approved, with its outcome.</summary>
    public ProposedAction From { get; }

    /// <summary>What becomes the work order. Empty for a task.</summary>
    public Estimate? Estimate => From.Estimate;

    /// <summary>What CarryOutActions runs.</summary>
    public Procedure Procedure => From.Chosen.Procedure;
}
