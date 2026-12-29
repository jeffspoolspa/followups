using Domain.Catalogs;

namespace Domain;

/// <summary>Domain service: which actions fix an issue. It decides, and never saves or calls another system.</summary>
public sealed class ActionLookup(ActionCatalog catalog)
{
    /// <summary>One issue in, its matching actions out, best first. Empty when nothing matches.</summary>
    public IReadOnlyList<CatalogAction> ActionsFor(CatalogIssue issue) =>
    [
        .. from match in catalog.Matches
           where match.IssueId == issue.Id
           join action in catalog.Actions on match.ActionId equals action.Id
           where !action.Retired
           orderby match.Rank
           select action,
    ];
}
