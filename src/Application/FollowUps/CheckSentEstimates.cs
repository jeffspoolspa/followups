using Application.Ports;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>Runs every few minutes. An estimate linked before the other system sent it is marked once it has been. It never sends anything.</summary>
public sealed class CheckSentEstimates(IFollowUps followUps, IWorkOrders orders, TimeProvider clock)
{
    /// <summary>One that fails is tried again the next time, and doesn't hold up the rest.</summary>
    public async Task Run(CancellationToken cancel = default)
    {
        List<Exception> failed = [];
        foreach (var id in (await followUps.Open(cancel)).Where(f => f.LinkedToReview.Count > 0).Select(f => f.Id))
        {
            try { await Check(id, cancel); }
            catch (Exception e) when (e is not OperationCanceledException) { failed.Add(e); }
        }
        if (failed.Count > 0) throw new AggregateException(failed);
    }

    private async Task Check(Guid followUpId, CancellationToken cancel)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        var found = await orders.Find(followUp.Customer, followUp.WorkOrdersSince, cancel);

        followUp = await followUps.Get(followUpId, cancel);   // the office may have saved since
        var before = followUp.Timeline.Count;
        foreach (var action in followUp.LinkedToReview)
            if (found.FirstOrDefault(w => w.Link == action.Link) is { } now) followUp.NoticeSent(action, now, new Stamp(StartsOn.By, clock.GetUtcNow()));
        if (followUp.Timeline.Count > before) await followUps.Save([followUp], cancel);
    }
}
