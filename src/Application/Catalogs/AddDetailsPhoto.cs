using Application.Ports;
using Domain.Catalogs;
using Domain.Events;

namespace Application.Catalogs;

/// <summary>The office adds a photo to a details template it is writing. Customers see it once a saved template shows it.</summary>
public sealed class AddDetailsPhoto(IDetailsPhotos photos)
{
    public async Task<Guid> Run(byte[] jpeg, Stamp stamp, CancellationToken cancel = default)
    {
        var photo = new DetailsPhoto(Guid.NewGuid(), jpeg);
        await photos.Add(photo, stamp, cancel);
        return photo.Id;
    }
}
