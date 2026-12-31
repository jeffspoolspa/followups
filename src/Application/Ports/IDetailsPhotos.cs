using Domain.Catalogs;
using Domain.Events;

namespace Application.Ports;

public interface IDetailsPhotos
{
    Task Add(DetailsPhoto photo, Stamp stamp, CancellationToken cancel);

    /// <summary>Nothing if there is no such photo.</summary>
    Task<DetailsPhoto?> Get(Guid id, CancellationToken cancel);
}
