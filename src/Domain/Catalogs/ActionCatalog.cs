namespace Domain.Catalogs;

/// <summary>What we can do, and which issues each action fixes. Only ActionLookup decides from it, and only EditCatalog changes it.</summary>
public sealed class ActionCatalog(IEnumerable<CatalogAction> actions, IEnumerable<Match> matches)
{
    private readonly List<CatalogAction> _actions = [.. actions];
    private readonly List<Match> _matches = [.. matches];

    public IReadOnlyList<CatalogAction> Actions => _actions;
    public IReadOnlyList<Match> Matches => _matches;

    internal void Save(CatalogAction action)
    {
        RuleBroken.Unless(action.Template is null || action.HasEstimate, $"{action.Name} doesn't have an estimate, so it can't have a template.");
        RuleBroken.Unless(action.Retired || action.Template is not { Retired: true }, "That template is retired.");
        IssueCatalog.Named(action.Name, _actions.Where(a => a.Id != action.Id && !a.Retired).Select(a => a.Name), action.Retired);
        IssueCatalog.Put(_actions, action, a => a.Id);
    }

    /// <summary>Gives every action that starts from this template the new version of it.</summary>
    internal void Use(EstimateTemplate template)
    {
        var used = _actions.Find(a => !a.Retired && a.Template?.Id == template.Id);
        RuleBroken.Unless(!template.Retired || used is null, $"{used?.Name} starts from this template. Change that action first.");
        for (var at = 0; at < _actions.Count; at++)
            if (_actions[at].Template?.Id == template.Id) _actions[at] = _actions[at] with { Template = template };
    }

    /// <summary>Replaces an issue's matches. The first is the one proposed, the rest are options.</summary>
    internal void Match(CatalogIssue issue, IReadOnlyList<Guid> actionIds)
    {
        RuleBroken.Unless(issue.NeedsAction || actionIds.Count == 0, $"{issue.Name} doesn't need an action, so it can't have one.");
        RuleBroken.Unless(actionIds.Distinct().Count() == actionIds.Count, "An action can match an issue only once.");
        RuleBroken.Unless(actionIds.All(id => _actions.Exists(a => a.Id == id)), "That action isn't in the catalog.");
        _matches.RemoveAll(m => m.IssueId == issue.Id);
        _matches.AddRange(actionIds.Select((id, at) => new Match(issue.Id, id, at + 1)));
    }
}

/// <summary>Says an action fixes an issue. Rank 1 is proposed, the rest are options.</summary>
public sealed record Match(Guid IssueId, Guid ActionId, int Rank);

/// <summary>Something we can do. An action has no price of its own: that is on its estimate.</summary>
/// <param name="Template">What its estimate starts with. Without one the estimate starts blank.</param>
/// <param name="WhenDone">A diagnosis goes back to review, for its repair estimate.</param>
public sealed record CatalogAction(
    Guid Id, string Name, Procedure Procedure, EstimateTemplate? Template = null,
    WhenDone WhenDone = WhenDone.Resolve, bool Retired = false)
{
    /// <summary>The customer approves an action with an estimate, and the office approves one without.</summary>
    public bool HasEstimate => Procedure == Procedure.CreateWorkOrder;
}

public enum WhenDone { Resolve, BackToReview }
