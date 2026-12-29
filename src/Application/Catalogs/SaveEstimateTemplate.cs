using Application.Ports;
using Domain.Catalogs;
using Domain.Events;

namespace Application.Catalogs;

/// <summary>The office creates, changes or retires a template, or saves an estimate it just filled in as a new one.</summary>
public sealed class SaveEstimateTemplate(ICatalogs catalogs)
{
    /// <param name="basedOn">The version the office was looking at.</param>
    public async Task Run(EstimateTemplate template, int basedOn, Stamp stamp, CancellationToken cancel = default)
    {
        var book = await catalogs.Get(cancel);
        CatalogMoved.Check(book, basedOn);
        await catalogs.Save(book, book.Save(template, stamp), cancel);
    }
}
