using Application.Ports;
using Domain;

namespace Application.FollowUps;

/// <summary>What the technician recorded at the linked visit, or at a quality control visit, read live each time.</summary>
public sealed class ViewVisitLog(IFollowUps followUps, IVisits visits)
{
    public async Task<IReadOnlyList<VisitLog>> Run(Guid followUpId, Guid? qualityVisit = null, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        if (qualityVisit is { } asked)
        {
            var visit = followUp.QualityVisits.FirstOrDefault(v => v.Id == asked) ?? throw new RuleBroken("That visit isn't on this follow-up.");
            return visit.Task is { } task ? await visits.LogsOf(followUp.Customer, task, visit.Date, cancel) : [];
        }
        return await visits.LogsOf(followUp.Customer, followUp.Visit ?? throw new RuleBroken("Link the visit first."), cancel);
    }
}
