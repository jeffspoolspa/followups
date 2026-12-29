using Application.Ports;
using Domain.Catalogs;
using Domain.Events;

namespace Application.Catalogs;

/// <summary>The office adds, changes or retires a catalog row. The only way to change which action an issue gets, or what its estimate starts with.</summary>
public sealed class EditCatalog(ICatalogs catalogs)
{
    /// <param name="edits">What one press of Save changed. All of it is saved, or none of it.</param>
    /// <param name="basedOn">The version the office was looking at.</param>
    public async Task Run(IReadOnlyList<CatalogEdit> edits, int basedOn, Stamp stamp, CancellationToken cancel = default)
    {
        var book = await catalogs.Get(cancel);
        CatalogMoved.Check(book, basedOn);
        await catalogs.Save(book, [.. edits.Select(edit => book.Edit(edit, stamp))], cancel);
    }
}
