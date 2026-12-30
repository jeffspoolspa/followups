using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;
using Action = Domain.FollowUps.Action;

namespace Application.FollowUps;

/// <summary>The office says which estimate or work order is for an action, that none of those found is, or that ours should be added.</summary>
public sealed class LinkWorkOrder(IFollowUps followUps, IWorkOrders orders)
{
    /// <summary>It is looked up again, so only a real one is linked, at the stage it is at now.</summary>
    public async Task Run(Opened opened, Guid actionId, string orderId, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        var found = (await orders.Find(followUp.Customer, followUp.WorkOrdersSince, cancel)).FirstOrDefault(w => w.Link.Id == orderId)
            ?? throw new RuleBroken("That one isn't there any more. Look again.");
        followUp.LinkWorkOrder(On(followUp, actionId), found, stamp);
        await followUps.Save([followUp], cancel);
    }

    public Task NoneMatch(Opened opened, Guid actionId, Stamp stamp, CancellationToken cancel = default) => Change(opened, actionId, (f, a) => f.DismissMatches(a, stamp), cancel);

    public Task Unlink(Opened opened, Guid actionId, Stamp stamp, CancellationToken cancel = default) => Change(opened, actionId, (f, a) => f.UnlinkRecord(a, stamp), cancel);

    /// <summary>CarryOutActions then adds it.</summary>
    public Task AskToAdd(Opened opened, Guid actionId, Stamp stamp, CancellationToken cancel = default) => Change(opened, actionId, (f, a) => f.AskWorkOrder(a, stamp), cancel);

    private async Task Change(Opened opened, Guid actionId, Action<FollowUp, Action> change, CancellationToken cancel)
    {
        var followUp = await opened.Get(followUps, cancel);
        change(followUp, On(followUp, actionId));
        await followUps.Save([followUp], cancel);
    }

    private static Action On(FollowUp followUp, Guid actionId) =>
        followUp.Actions.FirstOrDefault(a => a.Id == actionId) ?? throw new RuleBroken("That action isn't on this follow-up.");
}
