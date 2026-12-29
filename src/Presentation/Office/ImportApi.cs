using System.Security.Claims;
using Application.Catalogs;
using Application.FollowUps;
using Domain.Events;
using Infrastructure.Workers;
using Presentation.SignIn;

namespace Presentation.Office;

/// <summary>Brings a file from Airtable in: what the catalog is missing, then the follow-ups. Goes away after the switch.</summary>
internal static class ImportApi
{
    public static void MapImportApi(this WebApplication app) =>
        app.MapPost("/api/import", async (File file, ImportCatalog catalog, ImportFollowUps followUps, EventWorker worker, TimeProvider clock, ClaimsPrincipal person, CancellationToken cancel) =>
        {
            await catalog.Run(file.Catalog, new Stamp(person.Email(), clock.GetUtcNow()), cancel);
            var added = await followUps.Run(file.FollowUps, cancel);
            await worker.RunNow(cancel);
            return new { added, already = file.FollowUps.Count - added };
        }).AddEndpointFilter(Refusals.Say);

    public sealed record File(CatalogFile Catalog, IReadOnlyList<Imported> FollowUps);
}
