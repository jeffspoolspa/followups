using Domain;
using Domain.FollowUps;

namespace Application.Ports;

public interface IFollowUps
{
    /// <summary>Throws <see cref="RuleBroken"/> if there is none.</summary>
    Task<FollowUp> Get(Guid id, CancellationToken cancel);

    /// <summary>The one this customer link opens, if any.</summary>
    Task<FollowUp?> ByLink(string linkKey, CancellationToken cancel);

    /// <summary>Which of these ids are already saved.</summary>
    Task<IReadOnlySet<Guid>> Known(IReadOnlyCollection<Guid> ids, CancellationToken cancel);

    /// <summary>Those with an issue still open, oldest first.</summary>
    Task<IReadOnlyList<FollowUp>> Open(CancellationToken cancel);

    /// <summary>Those with every issue resolved, newest first.</summary>
    Task<IReadOnlyList<FollowUp>> Resolved(int most, CancellationToken cancel);

    /// <summary>Saves them and what they raised together. Throws <see cref="FollowUpMoved"/> if one was saved since it was read.</summary>
    Task Save(IReadOnlyList<FollowUp> followUps, CancellationToken cancel);
}

public sealed class FollowUpMoved() : Exception("This follow-up changed since you opened it. Reload to see it, then try again.")
{
    public static void Check(FollowUp followUp, int basedOn)
    {
        if (followUp.Version != basedOn) throw new FollowUpMoved();
    }
}
