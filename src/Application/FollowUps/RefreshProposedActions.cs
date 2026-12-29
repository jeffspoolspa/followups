using Application.Ports;
using Domain;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>A catalog change reaches every open follow-up that hasn't been sent.</summary>
public sealed class RefreshProposedActions(IFollowUps followUps, ICatalogs catalogs, TimeProvider clock)
{
    public async Task Run(CancellationToken cancel = default)
    {
        var lookup = new ActionLookup((await catalogs.Get(cancel)).Actions);
        foreach (var followUp in await followUps.Open(cancel))
            if (followUp.RefreshProposedActions(lookup, new Stamp(StartsOn.By, clock.GetUtcNow())))
                await followUps.Save([followUp], cancel);
    }
}
