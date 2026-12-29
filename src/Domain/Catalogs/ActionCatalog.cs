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
        action.Check();
        IssueCatalog.Named(action.Name, _actions.Where(a => a.Id != action.Id && !a.Retired).Select(a => a.Name), action.Retired);
        IssueCatalog.Put(_actions, action, a => a.Id);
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

/// <summary>Something we can do. Two are equal when everything about them is, lines included.</summary>
/// <param name="IsEstimate">The office fills in the lines for each customer, so it has none here.</param>
/// <param name="Lines">What it costs. An action without a price is approved by the office, any other by the customer.</param>
/// <param name="WhenDone">A diagnosis goes back to review, for its repair quote.</param>
public sealed record CatalogAction(
    Guid Id, string Name, bool IsEstimate, IReadOnlyList<Line> Lines, Procedure Procedure,
    WhenDone WhenDone = WhenDone.Resolve, bool Retired = false)
{
    public bool HasPrice => IsEstimate || Lines.Any(l => l.Price > 0);

    public bool Equals(CatalogAction? other) => other is not null
        && (Id, Name, IsEstimate, Procedure, WhenDone, Retired)
            .Equals((other.Id, other.Name, other.IsEstimate, other.Procedure, other.WhenDone, other.Retired))
        && Lines.SequenceEqual(other.Lines);

    public override int GetHashCode() => Id.GetHashCode();

    internal void Check()
    {
        Line.Check(Lines);
        RuleBroken.Unless(!IsEstimate || Lines.Count == 0, "An estimate has no set lines. The office fills them in for each customer.");
        RuleBroken.Unless(!HasPrice || Procedure is CreateWorkOrder, "Anything with a price goes on a work order.");
    }
}

public enum WhenDone { Resolve, BackToReview }
