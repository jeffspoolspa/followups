using Application.Ports;
using Domain;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>What the technician recorded at the linked visit, or at the visit an action made or moved, read live each time.</summary>
public sealed class ViewVisitLog(IFollowUps followUps, IVisits visits)
{
    public async Task<IReadOnlyList<VisitLog>> Run(Guid followUpId, Guid? actionId = null, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        if (actionId is { } id)
        {
            return followUp.StartOf(id) switch
            {
                (_, null) => [],   // not there yet
                (QualityControlInput made, { } task) => await visits.LogsOf(followUp.Customer, task, made.Date, cancel),
                (RescheduleInput moved, { } visit) => await visits.LogsOf(followUp.Customer, new Visit(visit, moved.Date, moved.Technician.Name), cancel),
                _ => throw new RuleBroken("That visit isn't on this follow-up."),
            };
        }
        return await visits.LogsOf(followUp.Customer, followUp.Visit ?? throw new RuleBroken("Link the visit first."), cancel);
    }
}
