using Domain.Catalogs;
using Domain.Events;

namespace Application.Ports;

public interface ICatalogs
{
    Task<CatalogBook> Get(CancellationToken cancel);

    /// <summary>Saves the catalogs and their events together. Throws <see cref="CatalogMoved"/> if someone saved since the book was read.</summary>
    Task Save(CatalogBook book, IReadOnlyList<DomainEvent> happened, CancellationToken cancel);
}

public sealed class CatalogMoved() : Exception("Someone else changed the catalog. Reload to see it, then try again.")
{
    public static void Check(CatalogBook book, int basedOn)
    {
        if (book.Version != basedOn) throw new CatalogMoved();
    }
}
