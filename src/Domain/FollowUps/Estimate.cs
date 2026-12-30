using Domain.Catalogs;

namespace Domain.FollowUps;

/// <summary>The parts and services that fulfill one action, with their prices. Once approved it becomes one work order.</summary>
public sealed class Estimate
{
    private Estimate(IReadOnlyList<Line> lines, bool edited) => (Lines, Edited) = (lines, edited);

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public IReadOnlyList<Line> Lines { get; private set; }

    /// <summary>The office changed it for this customer, so a change to its template no longer reaches it.</summary>
    public bool Edited { get; private set; }

    /// <summary>The customer's answer that stands, empty until they give one.</summary>
    public Outcome? Outcome { get; internal set; }

    public bool IsBlank => Lines.Count == 0;
    public decimal Total => Lines.Sum(l => l.Quantity * l.Price);

    /// <summary>A customer is never asked about an estimate that is blank or free by mistake.</summary>
    public bool NeedsPrice => Total <= 0;

    /// <summary>A line typed by hand can't go on a work order, so it is picked from the list before the estimate is sent.</summary>
    public bool NeedsPicking => Lines.Any(l => l.Listed is null);

    /// <summary>A copy of the action's template, blank if it has none. Null for an action whose tool is another.</summary>
    internal static Estimate? For(CatalogAction action) => action.Tool == Tool.CreateEstimate ? new(action.Template?.Lines ?? [], edited: false) : null;

    /// <summary>As the store saved it.</summary>
    public static Estimate Restore(Guid id, IReadOnlyList<Line> lines, bool edited, Outcome? outcome) => new(lines, edited) { Id = id, Outcome = outcome };

    internal void Edit(IReadOnlyList<Line> lines)
    {
        Line.Check(lines);
        (Lines, Edited) = ([.. lines], true);
    }

    internal Estimate Copy() => new(Lines, Edited);
}

/// <param name="Shown">Exactly what they saw, with the responsibility wording.</param>
public sealed record Outcome(Answer Answer, string By, DateTimeOffset At, Channel How, string Shown);

public enum Answer { Approved, Denied }
public enum Channel { Link, Phone }
