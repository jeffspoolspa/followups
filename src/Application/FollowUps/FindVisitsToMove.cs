using Application.Ports;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Shows the visits that can still be moved, the follow-up's own first. Saves nothing.</summary>
public sealed class FindVisitsToMove(IFollowUps followUps, IVisits visits, TimeProvider clock)
{
    public async Task<IReadOnlyList<FoundVisit>> Run(Guid followUpId, CancellationToken cancel = default) => await For(await followUps.Get(followUpId, cancel), cancel);

    internal async Task<IReadOnlyList<FoundVisit>> For(FollowUp followUp, CancellationToken cancel)
    {
        var today = FollowUp.OfficeDay(clock.GetUtcNow());
        var (from, to) = followUp.MoveWindow(today);
        return [.. followUp.ToMove((await visits.Find(followUp.Customer, from, to, cancel)).Where(v => !v.Logged), v => v.Visit, today)];
    }
}
