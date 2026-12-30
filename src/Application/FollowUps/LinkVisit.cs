using Application.Ports;
using Domain;
using Domain.Events;

namespace Application.FollowUps;

/// <summary>Someone confirms which visit a follow-up came from. The visit is looked up again, so only a real one is saved.</summary>
public sealed class LinkVisit(IFollowUps followUps, IVisits visits)
{
    /// <param name="visitId">Its id in the system it was found in.</param>
    public async Task Run(Opened opened, string visitId, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        var (from, to) = followUp.VisitWindow;
        var found = (await visits.Find(followUp.Customer, from, to, cancel)).FirstOrDefault(f => f.Visit.Link.Id == visitId)
            ?? throw new RuleBroken("That visit isn't there any more. Find it again.");
        followUp.LinkVisit(found.Visit, stamp);
        await followUps.Save([followUp], cancel);
    }
}
