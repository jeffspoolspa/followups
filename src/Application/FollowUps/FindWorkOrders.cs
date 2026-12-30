using Application.Ports;
using Domain;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>What the other system has for this customer, for the office to pick from. Changes nothing.</summary>
public sealed class FindWorkOrders(IFollowUps followUps, IWorkOrders orders)
{
    public async Task<IReadOnlyList<Candidate>> Run(Guid followUpId, Guid actionId, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        var action = followUp.Actions.FirstOrDefault(a => a.Id == actionId) ?? throw new RuleBroken("That action isn't on this follow-up.");
        var (possible, linked) = (followUp.PossibleMatches(action), followUp.Actions.Select(a => a.Link).ToHashSet());
        return [.. FollowUp.Likeliest(action, (await orders.Find(followUp.Customer, followUp.WorkOrdersSince, cancel)).Where(w => !linked.Contains(w.Link)))
            .Select(w => new Candidate(w, possible.Contains(w.Link))).OrderByDescending(c => c.Possible)];
    }
}

/// <param name="Possible">The check brought it up, and the office hasn't answered yet.</param>
public sealed record Candidate(ListedWorkOrder Order, bool Possible);
