using Domain.Catalogs;

namespace Domain.FollowUps;

/// <summary>A catalog action put forward for one or more issues, as the catalog had it.</summary>
public sealed class ProposedAction
{
    internal ProposedAction(CatalogAction chosen) : this(chosen, Estimate.For(chosen)) { }
    internal ProposedAction(CatalogAction chosen, Estimate? estimate) => (Chosen, Estimate) = (chosen, estimate);

    public Guid Id { get; } = Guid.CreateVersion7();
    public CatalogAction Chosen { get; }

    /// <summary>Its own, never shared with another action. Empty when the action has none, such as a return visit.</summary>
    public Estimate? Estimate { get; }

    /// <summary>The answer that stands, empty until someone gives one.</summary>
    public Outcome? Outcome { get; internal set; }

    internal ProposedAction Copy() => new(Chosen, Estimate?.Copy());

    /// <summary>The same action with the same lines, so nobody would see a difference.</summary>
    internal bool Matches(ProposedAction other) =>
        Chosen with { Template = null } == other.Chosen with { Template = null }
        && (Estimate?.Lines ?? []).SequenceEqual(other.Estimate?.Lines ?? []);
}

/// <param name="Shown">Exactly what they saw, with the responsibility wording.</param>
public sealed record Outcome(Answer Answer, string By, DateTimeOffset At, Channel How, string Shown);

public enum Answer { Approved, Denied }
public enum Channel { Link, Phone, Office }
