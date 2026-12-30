using Application.Ports;

namespace Application.FollowUps;

/// <summary>Looks for the visit a follow-up came from. Shows what it finds and saves nothing.</summary>
public sealed class FindVisits(IFollowUps followUps, IVisits visits)
{
    /// <returns>The likeliest first.</returns>
    public async Task<IReadOnlyList<FoundVisit>> Run(Guid followUpId, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        var (from, to) = followUp.VisitWindow;
        return [.. followUp.Closest(await visits.Find(followUp.Customer, from, to, cancel), found => found.Visit)];
    }
}
