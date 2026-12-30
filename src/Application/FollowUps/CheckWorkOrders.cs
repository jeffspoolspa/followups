using Application.Ports;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>Starts on ActionProposed and EstimateEdited. Brings up what may already cover an estimate, and never links or makes anything.</summary>
public sealed class CheckWorkOrders(IFollowUps followUps, IWorkOrders orders, TimeProvider clock)
{
    public async Task Run(Guid followUpId, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        if (followUp.ToCheck.Count == 0) return;
        var found = await orders.Find(followUp.Customer, followUp.WorkOrdersSince, cancel);

        followUp = await followUps.Get(followUpId, cancel);   // the office may have saved since
        var before = followUp.Timeline.Count;
        foreach (var action in followUp.ToCheck) followUp.MatchesFound(action, found, new Stamp(StartsOn.By, clock.GetUtcNow()));
        if (followUp.Timeline.Count > before) await followUps.Save([followUp], cancel);
    }
}
