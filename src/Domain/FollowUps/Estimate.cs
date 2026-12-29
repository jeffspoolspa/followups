using Domain.Catalogs;

namespace Domain.FollowUps;

/// <summary>The parts and services that fulfill one proposed action, and their prices. Becomes one work order once approved.</summary>
public sealed class Estimate
{
    private Estimate(IReadOnlyList<Line> lines, bool edited) => (Lines, Edited) = (lines, edited);

    public Guid Id { get; } = Guid.CreateVersion7();
    public IReadOnlyList<Line> Lines { get; private set; }

    /// <summary>The office changed it for this customer, so a change to its template no longer reaches it.</summary>
    public bool Edited { get; private set; }

    public bool IsBlank => Lines.Count == 0;
    public decimal Total => Lines.Sum(l => l.Quantity * l.Price);

    /// <summary>A copy of the action's template, blank if it has none. Null for an action that never has an estimate.</summary>
    internal static Estimate? For(CatalogAction action) => action.HasEstimate ? new(action.Template?.Lines ?? [], edited: false) : null;

    internal void Edit(IReadOnlyList<Line> lines)
    {
        Line.Check(lines);
        (Lines, Edited) = ([.. lines], true);
    }

    internal Estimate Copy() => new(Lines, Edited);
}
