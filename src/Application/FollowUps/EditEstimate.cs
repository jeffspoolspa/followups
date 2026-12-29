using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>The office sets the parts, services and prices for this customer. The template and the action stay as they are.</summary>
public sealed class EditEstimate(IFollowUps followUps)
{
    public async Task Run(Opened opened, Guid actionId, IReadOnlyList<Line> lines, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        var action = followUp.Actions.FirstOrDefault(a => a.Id == actionId) ?? throw new RuleBroken("That action isn't on this follow-up.");
        followUp.EditEstimate(action, lines, stamp);
        await followUps.Save([followUp], cancel);
    }
}
