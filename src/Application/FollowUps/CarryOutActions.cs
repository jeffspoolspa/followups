using Application.Ports;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Starts on ActionStarted, on EstimateApproved, and on WorkOrderAsked when the office adds our estimate before the customer answers. Every try
/// carries the event's id, so trying again never makes a second one.</summary>
public sealed class CarryOutActions(IFollowUps followUps, IWorkOrders orders, IVisits visits, TimeProvider clock)
{
    public async Task Run(Guid followUpId, Guid asked, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        if (followUp.WaitsFor(asked) is not { } action)
        {
            await Convert(followUp, asked, cancel);
            return;
        }
        var happened = followUp.Timeline.Single(e => e.Id == asked);
        var issues = string.Join(", ", followUp.Issues.Where(i => i.Action == action).Select(i => i.Entry.Name));
        var made = happened is ActionStarted started ? await visits.Schedule(asked, followUp.Customer, started.Visit, cancel)
            : await orders.Make(asked, new(followUp.Customer, happened is EstimateApproved ? WorkStage.Scheduled : WorkStage.Estimate,
                FollowUp.OfficeDay(happened.Stamp.At), $"{action.Chosen.Name}: {issues}", action.Estimate!), cancel);

        followUp = await followUps.Get(followUpId, cancel);   // it can take a while, and the office may have saved since
        if (made.Record is { } record) followUp.RecordIs(asked, record, Now);
        else followUp.RecordIsRefused(asked, made.Refused ?? "It was refused.", Now);
        await followUps.Save([followUp], cancel);
    }

    /// <summary>An estimate linked before the approval becomes the work order itself. Until that can be asked for, the office does it by hand.</summary>
    private async Task Convert(FollowUp followUp, Guid asked, CancellationToken cancel)
    {
        if (followUp.Timeline.FirstOrDefault(e => e.Id == asked) is not EstimateApproved { Action.Link: { } link } approved) return;
        if (!approved.Issues[0].History.TakeWhile(e => e.Id != asked).OfType<RecordLinked>().Any(e => e.Link == link)) return;
        followUp.AddNote($"{approved.Action.Chosen.Name} was approved. In {link.System}, change estimate {link.Id} to a general work order, mark it accepted and check its lines.", Now);
        await followUps.Save([followUp], cancel);
    }

    private Stamp Now => new(StartsOn.By, clock.GetUtcNow());
}
