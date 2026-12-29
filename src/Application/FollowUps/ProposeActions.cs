using Application.Ports;
using Domain;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>Gives every issue that needs an action the best match in the catalog. Running it again changes nothing.</summary>
public sealed class ProposeActions(IFollowUps followUps, ICatalogs catalogs, TimeProvider clock)
{
    public async Task Run(Guid followUpId, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        followUp.ProposeActions(new ActionLookup((await catalogs.Get(cancel)).Actions), new Stamp(StartsOn.By, clock.GetUtcNow()));
        await followUps.Save([followUp], cancel);
    }
}
