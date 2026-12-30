using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The customer answers, on the page their link opens or to the office by phone. Each answer is to one estimate.</summary>
public sealed class RecordOutcome(IFollowUps followUps, ICatalogs catalogs)
{
    /// <summary>Who the history names for an answer on the link.</summary>
    public const string Customer = "Customer";

    /// <summary>One press of the customer's button. It answers everything still waiting, or nothing.</summary>
    public async Task ByLink(string linkKey, IReadOnlyCollection<Guid> approved, IReadOnlyCollection<Guid> denied, DateTimeOffset at, CancellationToken cancel = default)
    {
        var followUp = await followUps.ByLink(linkKey, cancel) ?? throw new NoSuchLink();
        var items = Notice.ToAnswer(followUp, (await catalogs.Get(cancel)).Issues).Items.ToList();
        if (items.Count == 0 || !items.Select(i => i.ActionId).Order().SequenceEqual(approved.Concat(denied).Order()))
            throw new RuleBroken("Something here has changed since you opened it. Reload the page to see it.");

        foreach (var item in items)
            Record(followUp, item, denied.Contains(item.ActionId) ? Answer.Denied : Answer.Approved, denied.Count, Customer, at, Channel.Link);
        await followUps.Save([followUp], cancel);
    }

    /// <summary>What the customer told the office. Someone who declined can still accept once the office reopens it.</summary>
    public async Task ByPhone(Opened opened, Guid actionId, Answer answer, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        var item = Notice.Whole(followUp, (await catalogs.Get(cancel)).Issues).Items.FirstOrDefault(i => i.ActionId == actionId)
            ?? throw new RuleBroken("That action has no estimate to answer.");
        Record(followUp, item, answer, 1, stamp.By, stamp.At, Channel.Phone);
        await followUps.Save([followUp], cancel);
    }

    private static void Record(FollowUp followUp, Notice.Item item, Answer answer, int denied, string by, DateTimeOffset at, Channel how) =>
        followUp.RecordOutcome(followUp.Actions.Single(a => a.Id == item.ActionId),
            new(answer, by, at, how, answer == Answer.Denied ? $"{item.Words}\n{Notice.Handling(denied)}" : item.Words));
}

/// <summary>No follow-up has this link.</summary>
public sealed class NoSuchLink() : Exception("This link doesn't open anything.");
