using Application.Ports;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Starts on ActionStarted, on EstimateApproved, and on WorkOrderAsked when the office adds our estimate before the customer answers or asks
/// again for a work order that was refused. Every try carries the event's id, so trying again never makes a second one.</summary>
public sealed class CarryOutActions(IFollowUps followUps, IWorkOrders orders, IVisits visits, ITasks tasks, TimeProvider clock)
{
    public async Task Run(Guid followUpId, Guid asked, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        if (followUp.WaitsFor(asked) is not { } action)
        {
            await Accept(followUp, asked, cancel);
            return;
        }
        var happened = followUp.Timeline.Single(e => e.Id == asked);
        var issues = string.Join(", ", followUp.Issues.Where(i => i.Action == action).Select(i => i.Name));
        var made = happened is ActionStarted started ? await Use(started.Input, asked, followUp.Customer, cancel)
            : await orders.Make(asked, new(followUp.Customer, action.Status == ActionStatus.InProgress ? WorkStage.Scheduled : WorkStage.Estimate,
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

    /// <summary>An estimate linked before the approval becomes the work order itself. The note says what is left for the office.</summary>
    private async Task Accept(FollowUp followUp, Guid asked, CancellationToken cancel)
    {
        if (followUp.Timeline.FirstOrDefault(e => e.Id == asked) is not EstimateApproved { Action.Link: { } link } approved) return;
        if (!approved.Issues[0].History.TakeWhile(e => e.Id != asked).OfType<RecordLinked>().Any(e => e.Link == link)) return;
        var (name, agreed) = (approved.Action.Chosen.Name, approved.Action.Estimate!.Total);
        var (total, refused) = await orders.Accept(asked, link, cancel);

        followUp = await followUps.Get(followUp.Id, cancel);   // it can take a while, and the office may have saved since
        followUp.AddNote(refused is not null ? $"{name} was approved, but {link.System} estimate {link.Id} still needs changing to a general work order by hand: {refused} Then schedule it and check its lines."
            : $"{name} was approved, and {link.System} estimate {link.Id} is now a general work order. Set its status, technician and terms in {link.System}."
              + (total == agreed ? "" : $" Check its lines: it comes to {total:$#,0.00} there, and the customer approved {agreed:$#,0.00}."), Now);
        await followUps.Save([followUp], cancel);
    }

    private Stamp Now => new(StartsOn.By, clock.GetUtcNow());
}
