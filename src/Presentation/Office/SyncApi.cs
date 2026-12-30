using System.Security.Cryptography;
using System.Text;
using Application.FollowUps;
using Domain.Events;
using Infrastructure.Workers;

namespace Presentation.Office;

/// <summary>Where the Airtable sync sends its tickets. Nobody is signed in: the key is what lets it in, and this is all the key opens.
/// Without the setting it is closed. Goes away after the switch.</summary>
internal static class SyncApi
{
    public const string Header = "X-Sync-Key";

    public static void MapSyncApi(this WebApplication app, string? key) =>
        app.MapPost("/api/sync", async (IReadOnlyList<Ticket> tickets, SyncTickets sync, EventWorker worker, TimeProvider clock, CancellationToken cancel) =>
        {
            var synced = await sync.Run(tickets, new Stamp("Airtable", clock.GetUtcNow()), cancel);
            await worker.RunNow(cancel);
            return synced;
        }).AllowAnonymous().AddEndpointFilter(async (context, next) =>
            Opens(key, context.HttpContext.Request.Headers[Header]) ? await next(context) : Results.Unauthorized());

    private static bool Opens(string? key, string? sent) => key is { Length: > 0 } && sent is not null
        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(key)), SHA256.HashData(Encoding.UTF8.GetBytes(sent)));
}
