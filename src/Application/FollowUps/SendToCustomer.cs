using System.Buffers.Text;
using System.Security.Cryptography;
using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The office sends the whole follow-up as one link. It can't be unsent. NotifyCustomer then emails and texts it.</summary>
public sealed class SendToCustomer(IFollowUps followUps, IMessages messages)
{
    public async Task Run(Opened opened, SendTo to, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        to = SendTo.Checked(to.Email, to.Phone);
        if (messages.WhyNot(to) is { } why) throw new RuleBroken(why);
        followUp.Send(to, Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32)), stamp);
        await followUps.Save([followUp], cancel);
    }
}
