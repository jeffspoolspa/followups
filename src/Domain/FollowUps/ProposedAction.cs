using Domain.Catalogs;

namespace Domain.FollowUps;

/// <summary>A catalog action put forward for one or more issues, as the catalog had it.</summary>
public sealed class ProposedAction
{
    internal ProposedAction(CatalogAction chosen, IReadOnlyList<Line>? lines = null) => (Chosen, Lines) = (chosen, lines ?? chosen.Lines);

    public Guid Id { get; } = Guid.CreateVersion7();
    public CatalogAction Chosen { get; }

    /// <summary>Copied from the action, or filled in by the office for an estimate.</summary>
    public IReadOnlyList<Line> Lines { get; internal set; }

    /// <summary>Exactly one, empty until someone answers.</summary>
    public Outcome? Outcome { get; internal set; }

    public decimal Total => Lines.Sum(l => l.Quantity * l.Price);
    public bool IsEstimate => Chosen.Pricing == Pricing.Estimate;
    public bool NeedsFillingIn => IsEstimate && Lines.Count == 0;

    internal ProposedAction Copy() => new(Chosen, Lines);
}

/// <param name="Shown">Exactly what they saw, with the responsibility wording.</param>
public sealed record Outcome(Answer Answer, string By, DateTimeOffset At, Channel How, string Shown);

public enum Answer { Approved, Denied }
public enum Channel { Link, Phone, Office }
