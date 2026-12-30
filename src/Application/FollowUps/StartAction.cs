using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The office sends someone for an action that needs no estimate. The technician is looked up again, so only a real one is sent.
/// CarryOutActions then makes its task.</summary>
public sealed class StartAction(IFollowUps followUps, IVisits visits)
{
    /// <summary>Who the office can pick, by name.</summary>
    public async Task<IReadOnlyList<Person>> Technicians(CancellationToken cancel = default) =>
        [.. (await visits.Technicians(cancel)).OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)];

    public async Task Run(Opened opened, Guid actionId, DateOnly date, string technicianId, string check, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        var technician = (await visits.Technicians(cancel)).FirstOrDefault(t => t.Link.Id == technicianId) ?? throw new RuleBroken("Pick a technician.");
        var action = followUp.Actions.FirstOrDefault(a => a.Id == actionId) ?? throw new RuleBroken("That action isn't on this follow-up.");
        followUp.StartAction(action, new(date, technician, check), stamp);
        await followUps.Save([followUp], cancel);
    }
}
