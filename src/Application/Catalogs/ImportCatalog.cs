using Application.Ports;
using Domain.Catalogs;
using Domain.Events;

namespace Application.Catalogs;

/// <summary>Adds the rows of a catalog file that aren't in the catalog yet, by name. It changes nothing the office already has.</summary>
public sealed class ImportCatalog(ICatalogs catalogs)
{
    public async Task Run(CatalogFile file, Stamp stamp, CancellationToken cancel = default)
    {
        var book = await catalogs.Get(cancel);
        List<DomainEvent> happened = [];
        void Edit(CatalogEdit edit) => happened.Add(book.Edit(edit, stamp));

        foreach (var template in file.Templates.Where(t => Named(book.Templates, x => x.Name, x => x.Retired, t.Name) is null))
            Edit(new SaveTemplate(new(Guid.CreateVersion7(), template.Name, template.Lines)));
        foreach (var action in file.Actions.Where(a => Action(a.Name) is null))
            Edit(new SaveAction(new(Guid.CreateVersion7(), action.Name, action.NeedsEstimate ? Tool.CreateEstimate : Tool.CreateQualityControl,
                action.Template is null ? null : Named(book.Templates, x => x.Name, x => x.Retired, action.Template))));

        foreach (var row in file.Issues)
        {
            var type = Named(book.Issues.Types, t => t.Name, t => t.Retired, row.Type);
            if (type is null) Edit(new SaveType(type = new(Guid.CreateVersion7(), row.Type)));
            var subtype = Named(book.Issues.Subtypes.Where(s => s.TypeId == type.Id), s => s.Name, s => s.Retired, row.Subtype);
            if (subtype is null) Edit(new SaveSubtype(subtype = new(Guid.CreateVersion7(), type.Id, row.Subtype)));
            if (Named(book.Issues.Issues.Where(i => i.SubtypeId == subtype.Id), i => i.Name, i => i.Retired, row.Name) is not null) continue;
            var issue = new CatalogIssue(Guid.CreateVersion7(), subtype.Id, row.Name, row.Actions.Count > 0);
            Edit(new SaveIssue(issue));
            if (issue.NeedsAction) Edit(new SetMatches(issue.Id, [.. row.Actions.Select(name => Action(name)?.Id ?? Guid.Empty)]));
        }
        if (happened.Count > 0) await catalogs.Save(book, happened, cancel);

        CatalogAction? Action(string name) => Named(book.Actions.Actions, a => a.Name, a => a.Retired, name);
    }

    private static T? Named<T>(IEnumerable<T> rows, Func<T, string> name, Func<T, bool> retired, string wanted) where T : class =>
        rows.FirstOrDefault(r => !retired(r) && string.Equals(name(r), wanted, StringComparison.OrdinalIgnoreCase));
}

public sealed record CatalogFile(IReadOnlyList<CatalogFile.Template> Templates, IReadOnlyList<CatalogFile.Action> Actions, IReadOnlyList<CatalogFile.Issue> Issues)
{
    public sealed record Template(string Name, IReadOnlyList<Line> Lines);
    public sealed record Action(string Name, bool NeedsEstimate, string? Template);

    /// <param name="Actions">Best first. None means the issue is only kept on record.</param>
    public sealed record Issue(string Type, string Subtype, string Name, IReadOnlyList<string> Actions);
}
