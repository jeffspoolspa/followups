using Application.Ports;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Starts on ActionStarted, on EstimateApproved, and on WorkOrderAsked when the office adds our estimate before the customer answers. Every try
/// carries the event's id, so trying again never makes a second one.</summary>
public sealed class CarryOutActions(IFollowUps followUps, IWorkOrders orders, IVisits visits, ITasks tasks, TimeProvider clock)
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
        var issues = string.Join(", ", followUp.Issues.Where(i => i.Action == action).Select(i => i.Name));
        var made = happened is ActionStarted started ? await Use(started.Input, asked, followUp.Customer, cancel)
            : await orders.Make(asked, new(followUp.Customer, happened is EstimateApproved ? WorkStage.Scheduled : WorkStage.Estimate,
                FollowUp.OfficeDay(happened.Stamp.At), $"{action.Chosen.Name}: {issues}", action.Estimate!), cancel);

        followUp = await followUps.Get(followUpId, cancel);   // it can take a while, and the office may have saved since
        if (made.Record is { } record) followUp.RecordIs(asked, record, Now);
        else followUp.RecordIsRefused(asked, made.Refused ?? "It was refused.", Now);
        await followUps.Save([followUp], cancel);
    }

    private Task<Made> Use(ToolInput input, Guid key, Customer customer, CancellationToken cancel) => input switch
    {
        QualityControlInput visit => visits.Schedule(key, customer, visit, cancel),
        TaskNoteInput change => tasks.ReplaceNote(key, customer, change, cancel),
        RescheduleInput change => visits.Move(key, customer, change, cancel),
        _ => throw new ArgumentOutOfRangeException(nameof(input), $"{input.GetType().Name} has no tool."),
    };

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
