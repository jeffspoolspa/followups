using Domain.Catalogs;

namespace Domain.FollowUps;

/// <summary>What we do about one or more issues: a catalog action, as the catalog had it. Proposed first, then carried out.</summary>
public sealed class Action
{
    internal Action(CatalogAction chosen) : this(chosen, Estimate.For(chosen)) { }
    private Action(CatalogAction chosen, Estimate? estimate) => (Chosen, Estimate) = (chosen, estimate);

    public Guid Id { get; private init; } = Guid.CreateVersion7();
    public CatalogAction Chosen { get; }
    public ActionStatus Status { get; internal set; } = ActionStatus.Proposed;

    /// <summary>Its own, never shared with another action. Empty when its tool isn't an estimate, such as a quality control visit.</summary>
    public Estimate? Estimate { get; }

    /// <summary>Its work order, the task made or changed for it, or the visit it moved. While the estimate waits for an answer, the same estimate in the other system, if there is one.</summary>
    public LinkedRecord? Link { get; internal set; }

    /// <summary>As the store saved it.</summary>
    public static Action Restore(Guid id, CatalogAction chosen, ActionStatus status, Estimate? estimate, LinkedRecord? link) =>
        new(chosen, estimate) { Id = id, Status = status, Link = link };

    /// <summary>Proposed again with a fresh, unanswered copy of its estimate.</summary>
    internal Action Copy() => new(Chosen, Estimate?.Copy());

    /// <summary>Proposed again as the catalog has it now, keeping its estimate and what it is linked to.</summary>
    internal Action With(CatalogAction chosen) => new(chosen, Estimate) { Link = Link };

    /// <summary>Nothing about it is different, its template included.</summary>
    internal bool Same(Action other) => Chosen == other.Chosen && Matches(other);

    /// <summary>The same action with the same lines, so nobody would see a difference.</summary>
    internal bool Matches(Action other) =>
        Chosen with { Template = null } == other.Chosen with { Template = null }
        && (Estimate?.Lines ?? []).SequenceEqual(other.Estimate?.Lines ?? []);
}

public enum ActionStatus { Proposed, InProgress, Completed }
