using Application.Ports;
using Domain;

namespace Application.FollowUps;

/// <summary>The office reads what passed between us and the customer since a follow-up was sent. Nothing of it is saved.</summary>
public sealed class ReadConversation(IFollowUps followUps, ITalk talk)
{
    public async Task<Talk> Run(Guid followUpId, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        if (!followUp.Sent) throw new RuleBroken("Send the follow-up first.");
        return await talk.Read(followUp.SentTo!, followUp.SentAt!.Value, followUp.Outgoing, cancel);
    }
}
