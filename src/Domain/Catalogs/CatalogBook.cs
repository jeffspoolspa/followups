using Domain.Events;

namespace Domain.Catalogs;

/// <summary>The catalogs the office edits. Each edit checks the rules, and raises CatalogChanged.</summary>
public sealed class CatalogBook(IssueCatalog issues, ActionCatalog actions, IEnumerable<EstimateTemplate> templates, int version)
{
    private readonly List<EstimateTemplate> _templates = [.. templates];

    /// <summary>Goes up by one with every save, so an edit made from an older page is refused instead of undoing someone's work.</summary>
    public int Version { get; } = version;
    public IssueCatalog Issues { get; } = issues;
    public ActionCatalog Actions { get; } = actions;
    public IReadOnlyList<EstimateTemplate> Templates => _templates;

    public CatalogChanged Edit(CatalogEdit edit, Stamp stamp)
    {
        switch (edit)
        {
            case SaveType e: Issues.Save(e.Type); break;
            case SaveSubtype e: Issues.Save(e.Subtype); break;
            case SaveIssue e:
                RuleBroken.Unless(e.Issue.NeedsAction || Actions.Matches.All(m => m.IssueId != e.Issue.Id),
                    $"Remove the actions matched to {e.Issue.Name} first.");
                Issues.Save(e.Issue);
                break;
            case SaveAction e:
                RuleBroken.Unless(e.Action.Template is null || _templates.Contains(e.Action.Template), "That template isn't in the catalog.");
                Actions.Save(e.Action);
                break;
            case SaveTemplate e:
                e.Template.Check(_templates);
                Actions.Use(e.Template);
                IssueCatalog.Put(_templates, e.Template, t => t.Id);
                break;
            case SaveDetails e: Issues.Save(e.Details); break;
            case SetMatches e: Actions.Match(Issues.Issue(e.IssueId), e.ActionIds); break;
            default: throw new ArgumentOutOfRangeException(nameof(edit));
        }
        return new CatalogChanged(edit, stamp);
    }
}

/// <summary>One change to a catalog. Saving a row adds it, changes it or retires it.</summary>
public abstract record CatalogEdit;
public sealed record SaveType(IssueType Type) : CatalogEdit;
public sealed record SaveSubtype(Subtype Subtype) : CatalogEdit;
public sealed record SaveIssue(CatalogIssue Issue) : CatalogEdit;
public sealed record SaveAction(CatalogAction Action) : CatalogEdit;
public sealed record SaveTemplate(EstimateTemplate Template) : CatalogEdit;
public sealed record SaveDetails(DetailsTemplate Details) : CatalogEdit;
public sealed record SetMatches(Guid IssueId, IReadOnlyList<Guid> ActionIds) : CatalogEdit;
