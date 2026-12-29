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
/// <param name="Lines">Empty for an estimate: the office fills them in for each customer.</param>
/// <param name="WhenDone">A diagnosis goes back to review, for its repair quote.</param>
public sealed record CatalogAction(
    Guid Id, string Name, Pricing Pricing, IReadOnlyList<Line> Lines, Approver ApprovedBy, Procedure Procedure,
    WhenDone WhenDone = WhenDone.Resolve, bool Retired = false)
{
    public bool Equals(CatalogAction? other) => other is not null
        && (Id, Name, Pricing, ApprovedBy, Procedure, WhenDone, Retired)
            .Equals((other.Id, other.Name, other.Pricing, other.ApprovedBy, other.Procedure, other.WhenDone, other.Retired))
        && Lines.SequenceEqual(other.Lines);

    public override int GetHashCode() => Id.GetHashCode();

    internal void Check()
    {
        Line.Check(Lines);
        switch (Pricing)
        {
            case Pricing.Fixed:
                RuleBroken.Unless(Lines.Sum(l => l.Quantity * l.Price) > 0, "An action with a set price needs lines that add up to more than zero.");
                break;
            case Pricing.Estimate:
                RuleBroken.Unless(Lines.Count == 0, "An estimate has no set lines. The office fills them in for each customer.");
                break;
            case Pricing.Free:
                RuleBroken.Unless(Lines.All(l => l.Price == 0), "A free action can't have a price.");
                break;
        }
        RuleBroken.Unless(Pricing == Pricing.Free || ApprovedBy == Approver.Customer, "The customer approves anything with a price.");
        RuleBroken.Unless(Pricing == Pricing.Free || Procedure is CreateWorkOrder, "Anything with a price goes on a work order.");
    }
}

public enum Pricing { Fixed, Estimate, Free }
public enum Approver { Customer, Office }
public enum WhenDone { Resolve, BackToReview }
