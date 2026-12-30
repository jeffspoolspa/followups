using Application.Ports;
using Domain;

namespace Application.FollowUps;

/// <summary>What the technician recorded at the linked visit, read live each time.</summary>
public sealed class ViewVisitLog(IFollowUps followUps, IVisits visits)
{
    public async Task<IReadOnlyList<VisitLog>> Run(Guid followUpId, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        return await visits.LogsOf(followUp.Customer, followUp.Visit ?? throw new RuleBroken("Link the visit first."), cancel);
    }
}
