using Application.Ports;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>Moves issues into their own follow-up, to track them separately.</summary>
public sealed class SplitFollowUp(IFollowUps followUps)
{
    /// <returns>The new follow-up.</returns>
    public async Task<Guid> Run(Opened opened, IReadOnlyList<Guid> issueIds, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        var split = followUp.Split([.. issueIds.Distinct().Select(followUp.Issue)], stamp);
        await followUps.Save([followUp, split], cancel);
        return split.Id;
    }
}
