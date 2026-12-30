using System.Buffers.Text;
using System.Security.Cryptography;
using Application.Ports;
using Domain;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>The office sends the whole follow-up as one link. It can't be unsent. EmailNotice then writes the email.</summary>
public sealed class SendToCustomer(IFollowUps followUps, IMessages messages)
{
    public async Task Run(Opened opened, string to, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        if (messages.WhyNot(to) is { } why) throw new RuleBroken(why);
        followUp.Send(to, Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32)), stamp);
        await followUps.Save([followUp], cancel);
    }
}
