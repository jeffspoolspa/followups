namespace Domain.Catalogs;

/// <summary>Saved lines the office can start an estimate from. They are copied, so a later change never touches an estimate.</summary>
public sealed record EstimateTemplate(Guid Id, string Name, IReadOnlyList<Line> Lines, bool Retired = false)
{
    internal void Check(IEnumerable<EstimateTemplate> all)
    {
        IssueCatalog.Named(Name, all.Where(t => t.Id != Id && !t.Retired).Select(t => t.Name), Retired);
        RuleBroken.Unless(Lines.Count > 0, "A template needs at least one line.");
        Line.Check(Lines);
    }
}
