using Application.Ports;
using Domain;

namespace Application.FollowUps;

/// <summary>What the technician recorded at the linked visit, or at the visit an action was started with, read live each time.</summary>
public sealed class ViewVisitLog(IFollowUps followUps, IVisits visits)
{
    public async Task<IReadOnlyList<VisitLog>> Run(Guid followUpId, Guid? actionId = null, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        if (actionId is { } id)
        {
            var (visit, task) = followUp.VisitFor(id) ?? throw new RuleBroken("That visit isn't on this follow-up.");
            return task is not null ? await visits.LogsOf(followUp.Customer, task, visit.Date, cancel) : [];
        }
        return await visits.LogsOf(followUp.Customer, followUp.Visit ?? throw new RuleBroken("Link the visit first."), cancel);
    }
}
