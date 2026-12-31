using Application.Ports;
using Domain.Catalogs;
using Domain.Events;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Postgres;

public sealed class DetailsPhotoStore(DbContextOptions<FollowUpsDb> options) : IDetailsPhotos
{
    public async Task Add(DetailsPhoto photo, Stamp stamp, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        db.Add(new DetailsPhotoRow(photo.Id, photo.Jpeg, stamp.At.ToUniversalTime(), stamp.By));
        await db.SaveChangesAsync(cancel);
    }

    public async Task<DetailsPhoto?> Get(Guid id, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        var row = await db.Set<DetailsPhotoRow>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancel);
        return row is null ? null : new(row.Id, row.Jpeg);
    }
}
