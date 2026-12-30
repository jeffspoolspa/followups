using Application.Ports;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Runs every few minutes. A sent follow-up whose customer has said something since is marked as replied, until the office
/// opens it. It never sends anything.</summary>
public sealed class CheckReplies(IFollowUps followUps, IConversations conversations, ITalk talk)
{
    /// <summary>One that fails is asked again the next time, from the same point, and doesn't hold up the rest.</summary>
    public async Task Run(CancellationToken cancel = default)
    {
        var sent = (await followUps.Open(cancel)).Where(f => f.Sent).ToList();
        var known = await conversations.Of([.. sent.Select(f => f.Id)], cancel);
        List<Exception> failed = [];
        foreach (var followUp in sent)
        {
            var conversation = known[followUp.Id];
            var news = false;
            foreach (var way in Enum.GetValues<Way>())
            {
                try
                {
                    if (await talk.LastReply(followUp.SentTo!, way, followUp.SentAt!.Value, followUp.Outgoing, cancel) is not { } reply
                        || (conversation.LastHeard.TryGetValue(way, out var heard) && heard >= reply.At)) continue;
                    conversation.Heard(way, reply.At);
                    news = true;
                }
                catch (Exception e) when (!cancel.IsCancellationRequested) { failed.Add(e); }
            }
            if (news) await conversations.Save(conversation, cancel);
        }
        if (failed.Count > 0) throw new AggregateException(failed);
    }
}
