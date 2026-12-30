namespace Domain.Catalogs;

/// <summary>Everything a technician can report. The follow-up form reads it directly.
/// Rows are retired, never deleted, so old issues still read right.</summary>
public sealed class IssueCatalog(IEnumerable<IssueType> types, IEnumerable<Subtype> subtypes, IEnumerable<CatalogIssue> issues,
    IEnumerable<DetailsTemplate> details)
{
    private readonly List<IssueType> _types = [.. types];
    private readonly List<Subtype> _subtypes = [.. subtypes];
    private readonly List<CatalogIssue> _issues = [.. issues];
    private readonly List<DetailsTemplate> _details = [.. details];

    public IReadOnlyList<IssueType> Types => _types;
    public IReadOnlyList<Subtype> Subtypes => _subtypes;
    public IReadOnlyList<CatalogIssue> Issues => _issues;
    public IReadOnlyList<DetailsTemplate> Details => _details;

    /// <summary>What a technician can still pick: the issue, its subtype and its type are all in use.</summary>
    public IReadOnlyList<CatalogIssue> Choices => [.. _issues.Where(InUse)];

    public CatalogIssue Issue(Guid id) => _issues.Find(i => i.Id == id) ?? throw new RuleBroken("That issue isn't in the catalog.");

    /// <summary>What there is to read about an issue, if anything.</summary>
    public DetailsTemplate? DetailsOf(CatalogIssue issue) => _details.Find(d => d.Id == issue.DetailsId);

    /// <summary>An issue the catalog doesn't have, under as much of it as the technician got to: a subtype, a type, or neither.</summary>
    public Other Other(string label, Guid? typeId, Guid? subtypeId)
    {
        RuleBroken.Unless(label.Trim().Length > 0, "Name the issue.");
        var subtype = subtypeId is null ? null : _subtypes.Find(s => s.Id == subtypeId && s.TypeId == typeId && !s.Retired);
        RuleBroken.Unless((subtypeId is null || subtype is not null) && (typeId is null || _types.Exists(t => t.Id == typeId && !t.Retired)),
            "That part of the list was just removed. Reload and pick again.");
        return new(label.Trim(), typeId, subtypeId);
    }

    internal void Save(IssueType type)
    {
        Named(type.Name, _types.Where(t => t.Id != type.Id && !t.Retired).Select(t => t.Name), type.Retired);
        Put(_types, type, t => t.Id);
    }

    internal void Save(Subtype subtype)
    {
        RuleBroken.Unless(_types.Exists(t => t.Id == subtype.TypeId), "A subtype belongs to a type in the catalog.");
        Named(subtype.Name, _subtypes.Where(s => s.Id != subtype.Id && s.TypeId == subtype.TypeId && !s.Retired).Select(s => s.Name), subtype.Retired);
        Put(_subtypes, subtype, s => s.Id);
    }

    internal void Save(CatalogIssue issue)
    {
        RuleBroken.Unless(_subtypes.Exists(s => s.Id == issue.SubtypeId), "An issue belongs to a subtype in the catalog.");
        RuleBroken.Unless(!_issues.Exists(i => i.Id == issue.Id && i.SubtypeId != issue.SubtypeId), "An issue stays in its subtype. Remove it there and add it to the other one.");
        Named(issue.Name, _issues.Where(i => i.Id != issue.Id && i.SubtypeId == issue.SubtypeId && !i.Retired).Select(i => i.Name), issue.Retired);
        RuleBroken.Unless(issue.DetailsId is null || issue.Retired || DetailsOf(issue) is { Retired: false }, "That details template isn't in the catalog.");
        Put(_issues, issue, i => i.Id);
    }

    internal void Save(DetailsTemplate details)
    {
        details.Check(_details);
        var used = Choices.FirstOrDefault(i => i.DetailsId == details.Id);
        RuleBroken.Unless(!details.Retired || used is null, $"{used?.Name} uses this template. Change that issue first.");
        Put(_details, details, d => d.Id);
    }

    private bool InUse(CatalogIssue issue)
    {
        var subtype = _subtypes.Single(s => s.Id == issue.SubtypeId);
        return !issue.Retired && !subtype.Retired && !_types.Single(t => t.Id == subtype.TypeId).Retired;
    }

    internal static void Named(string name, IEnumerable<string> others, bool retired)
    {
        RuleBroken.Unless(!string.IsNullOrWhiteSpace(name), "It needs a name.");
        RuleBroken.Unless(retired || !others.Contains(name, StringComparer.OrdinalIgnoreCase), $"There is already one called {name}.");
    }

    internal static void Put<T>(List<T> rows, T row, Func<T, Guid> id)
    {
        var at = rows.FindIndex(r => id(r) == id(row));
        if (at < 0) rows.Add(row);
        else rows[at] = row;
    }
}

/// <summary>Equipment, water, chemical refill.</summary>
public sealed record IssueType(Guid Id, string Name, bool Retired = false);

/// <summary>Salt cell, green pool, bicarb. Belongs to one type, so a wrong pair can't be picked.</summary>
public sealed record Subtype(Guid Id, Guid TypeId, string Name, bool Retired = false);

/// <summary>An issue the catalog doesn't have, in the technician's words, and where they were in the catalog when they picked Other.</summary>
public sealed record Other(string Label, Guid? TypeId, Guid? SubtypeId);

/// <summary>The issue itself: calcium build-up, check cell light on. It is added to a subtype, and retired to remove it.</summary>
/// <param name="NeedsAction">False: kept on record, resolved on arrival.</param>
/// <param name="DetailsId">The details template the customer can open. Null when there is nothing more to tell them.</param>
public sealed record CatalogIssue(Guid Id, Guid SubtypeId, string Name, bool NeedsAction = true, bool Retired = false, Guid? DetailsId = null);
