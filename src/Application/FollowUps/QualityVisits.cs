using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The office sends someone to look before it decides. The technician is looked up again, so only a real one is asked.</summary>
public sealed class AskQualityVisit(IFollowUps followUps, IVisits visits)
{
    /// <summary>Who the office can pick, by name.</summary>
    public async Task<IReadOnlyList<Person>> Technicians(CancellationToken cancel = default) =>
        [.. (await visits.Technicians(cancel)).OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)];

    public async Task Run(Opened opened, DateOnly date, string technicianId, string check, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        var technician = (await visits.Technicians(cancel)).FirstOrDefault(t => t.Link.Id == technicianId) ?? throw new RuleBroken("Pick a technician.");
        followUp.AskQualityVisit(date, technician, check, stamp);
        await followUps.Save([followUp], cancel);
    }
}

/// <summary>Starts on QualityVisitAsked. Every try carries the event's id, so trying again never makes a second visit.</summary>
public sealed class ScheduleQualityVisit(IFollowUps followUps, IVisits visits, TimeProvider clock)
{
    public async Task Run(Guid followUpId, Guid asked, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        var visit = followUp.QualityVisits.Single(v => v.Id == asked);
        if (visit is not { Task: null, Refused: null }) return;
        var scheduled = await visits.Schedule(asked, followUp.Customer, visit, cancel);

        followUp = await followUps.Get(followUpId, cancel);   // it can take a while, and the office may have saved since
        var stamp = new Stamp(StartsOn.By, clock.GetUtcNow());
        if (scheduled.Task is { } task) followUp.QualityVisitIs(asked, task, stamp);
        else followUp.QualityVisitIsRefused(asked, scheduled.Refused ?? "It was refused.", stamp);
        await followUps.Save([followUp], cancel);
    }
}
