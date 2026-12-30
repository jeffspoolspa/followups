using Application.Ports;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>Starts on FollowUpSent. Every try carries the event's id, so trying again never makes a second email.</summary>
public sealed class EmailNotice(IFollowUps followUps, ICatalogs catalogs, IMessages messages, TimeProvider clock)
{
    public async Task Run(Guid followUpId, Guid sentEvent, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        var to = followUp.History.OfType<FollowUpSent>().Single(e => e.Id == sentEvent).To;
        var notice = Notice.ToAnswer(followUp, (await catalogs.Get(cancel)).Issues);
        if (notice.Groups.Count == 0) return;   // every answer came in by phone first
        if (await messages.SendNotice(sentEvent, to, notice, followUp.LinkKey!, cancel)) return;

        await messages.TellOfficeNotSent(sentEvent, followUp.Customer, to, cancel);
        followUp.AddNote($"The email to {to} didn't go. Call the customer and record their answers here.", new Stamp(StartsOn.By, clock.GetUtcNow()));
        await followUps.Save([followUp], cancel);
    }
}
