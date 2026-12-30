using Application.Ports;
using Domain;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The office reads what passed between us and the customer since a follow-up was sent. Nothing of it is saved.</summary>
public sealed class ReadConversation(IFollowUps followUps, IConversations conversations, ITalk talk)
{
    /// <returns>With how far the customer has got each way, and which of those the office hasn't seen.</returns>
    public async Task<(Talk Talk, IReadOnlyDictionary<Way, DateTimeOffset> UpTo, IReadOnlyList<Way> New)> Run(Guid followUpId, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        if (!followUp.Sent) throw new RuleBroken("Send the follow-up first.");
        var read = await talk.Read(followUp.SentTo!, followUp.SentAt!.Value, followUp.Outgoing, cancel);
        var upTo = read.Said.Where(m => m.FromCustomer).GroupBy(m => m.Way).ToDictionary(g => g.Key, g => g.Max(m => m.At));
        var conversation = (await conversations.Of([followUpId], cancel))[followUpId];
        return (read, upTo, [.. upTo.Where(u => conversation.IsNew(u.Key, u.Value)).Select(u => u.Key)]);
    }
}
