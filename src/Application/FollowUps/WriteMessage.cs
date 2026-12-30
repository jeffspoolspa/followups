using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The office texts or emails the customer, where the follow-up went. It goes once, right away, or not at all.</summary>
public sealed class WriteMessage(IFollowUps followUps, IMessages messages, ITalk talk)
{
    private const int Tries = 3;

    /// <param name="messageId">The same when the office tries again, so the customer never gets it twice.</param>
    public async Task Run(Guid followUpId, Guid messageId, Way way, string text, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        text = FollowUp.Checked(way, text);
        var to = followUp.AddressFor(way);
        if (messages.WhyNot(way == Way.Text ? new(null, to) : new(to)) is { } why) throw new RuleBroken(why);

        var answers = way == Way.Email ? await EmailToAnswer(followUp, cancel) : null;
        var named = way == Way.Text ? "text" : "email";
        switch (await talk.Write(messageId, way, to, text, answers, cancel))
        {
            case Delivery.Refused: throw new RuleBroken($"The {named} to {to} was refused, so it didn't go. Call the customer instead.");
            case Delivery.Unsure: throw new RuleBroken($"The {named} may or may not have gone. Look for it here in a few minutes before you send it again.");
        }
        await Keep(followUp, messageId, way, stamp);
    }

    private async Task<Reply?> EmailToAnswer(FollowUp followUp, CancellationToken cancel)
    {
        try { return await talk.EmailToAnswer(followUp.SentTo!, followUp.SentAt!.Value, followUp.Outgoing, cancel); }
        catch (Exception e) when (!cancel.IsCancellationRequested) { throw new NotSentYet(e); }
    }

    /// <summary>It has gone, so this isn't cancelled, and someone else's save in between doesn't lose it.</summary>
    private async Task Keep(FollowUp followUp, Guid messageId, Way way, Stamp stamp)
    {
        for (var tried = 1; ; tried++)
        {
            followUp.MessageSent(messageId, way, stamp);
            try { await followUps.Save([followUp], CancellationToken.None); return; }
            catch (FollowUpMoved) when (tried < Tries) { followUp = await followUps.Get(followUp.Id, CancellationToken.None); }
        }
    }
}
