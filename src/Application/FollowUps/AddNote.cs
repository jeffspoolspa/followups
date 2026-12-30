using Application.Ports;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>The office writes a note on a follow-up, at any stage. Nothing else about it changes.</summary>
public sealed class AddNote(IFollowUps followUps)
{
    public async Task Run(Opened opened, string text, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        followUp.AddNote(text, stamp);
        await followUps.Save([followUp], cancel);
    }
}
