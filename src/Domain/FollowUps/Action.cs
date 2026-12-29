using Domain.Catalogs;

namespace Domain.FollowUps;

/// <summary>Work we have agreed to do. Made only from an approved proposed action, and its lines never change.</summary>
public sealed class Action
{
    internal Action(ProposedAction from) => (From, Lines) = (from, from.Lines);

    public Guid Id { get; } = Guid.CreateVersion7();

    /// <summary>What was approved, with its outcome.</summary>
    public ProposedAction From { get; }
    public IReadOnlyList<Line> Lines { get; }

    /// <summary>What CarryOutActions runs.</summary>
    public Procedure Procedure => From.Chosen.Procedure;
}
