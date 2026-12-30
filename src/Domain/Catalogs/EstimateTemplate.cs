namespace Domain.Catalogs;

/// <summary>The parts and services an estimate starts with. Two are equal when everything about them is, lines included.</summary>
public sealed record EstimateTemplate(Guid Id, string Name, IReadOnlyList<Line> Lines, bool Retired = false)
{
    public bool Equals(EstimateTemplate? other) => other is not null
        && (Id, Name, Retired).Equals((other.Id, other.Name, other.Retired)) && Lines.SequenceEqual(other.Lines);

    public override int GetHashCode() => Id.GetHashCode();

    internal void Check(IEnumerable<EstimateTemplate> all)
    {
        IssueCatalog.Named(Name, all.Where(t => t.Id != Id && !t.Retired).Select(t => t.Name), Retired);
        RuleBroken.Unless(Lines.Count > 0, "A template needs at least one line.");
        Line.Check(Lines);
        RuleBroken.Unless(Retired || Lines.All(l => l.Listed is not null), $"Pick every line of {Name} from the parts and services list first.");
    }
}
