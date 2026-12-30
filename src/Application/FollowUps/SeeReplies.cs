using Application.Ports;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The office was shown a conversation up to here, so its replies are no longer new. One that came since still is.</summary>
public sealed class SeeReplies(IFollowUps followUps, IConversations conversations)
{
    /// <returns>Whether there is still one the office hasn't seen.</returns>
    public async Task<bool> Run(Guid followUpId, IReadOnlyDictionary<Way, DateTimeOffset> upTo, CancellationToken cancel = default)
    {
        await followUps.Get(followUpId, cancel);   // refused if there is none
        var conversation = (await conversations.Of([followUpId], cancel))[followUpId];
        foreach (var (way, at) in upTo) conversation.Seen(way, at);
        await conversations.Save(conversation, cancel);
        return conversation.Replied;
    }
}
