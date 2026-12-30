using Application.Ports;

namespace Application.FollowUps;

/// <summary>What the customer sees when they open their link, with the answers they have given. Opening it changes nothing.</summary>
public sealed class OpenLink(IFollowUps followUps, ICatalogs catalogs)
{
    public async Task<Notice> Run(string linkKey, CancellationToken cancel = default) =>
        Notice.Sent(await followUps.ByLink(linkKey, cancel) ?? throw new NoSuchLink(), (await catalogs.Get(cancel)).Issues);
}
