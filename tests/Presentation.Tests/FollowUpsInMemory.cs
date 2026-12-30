using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Presentation.Tests;

/// <summary>Follow-ups and their events in memory. The real store is tested on Postgres.</summary>
internal sealed class FollowUpsInMemory : IFollowUps, IEvents
{
    private readonly Dictionary<Guid, FollowUp> _saved = [];
    private readonly List<Waiting> _waiting = [];

    public Task<FollowUp> Get(Guid id, CancellationToken cancel) => Task.FromResult(_saved.GetValueOrDefault(id) ?? throw new RuleBroken("There is no such follow-up."));
    public Task<FollowUp?> ByLink(string linkKey, CancellationToken cancel) => Task.FromResult(_saved.Values.SingleOrDefault(f => f.LinkKey == linkKey));
    public Task<IReadOnlySet<Guid>> Known(IReadOnlyCollection<Guid> ids, CancellationToken cancel) => Task.FromResult<IReadOnlySet<Guid>>(ids.Where(_saved.ContainsKey).ToHashSet());
    public Task<IReadOnlyList<FollowUp>> Open(CancellationToken cancel) => Those(f => f.Status != IssueStatus.Resolved);
    public Task<IReadOnlyList<FollowUp>> Resolved(int most, CancellationToken cancel) => Those(f => f.Status == IssueStatus.Resolved);

    private Task<IReadOnlyList<FollowUp>> Those(Func<FollowUp, bool> which) => Task.FromResult<IReadOnlyList<FollowUp>>([.. _saved.Values.Where(which)]);

    public Task Save(IReadOnlyList<FollowUp> followUps, CancellationToken cancel)
    {
        foreach (var f in followUps)
        {
            _waiting.AddRange(f.TakeRaised().Where(e => e is FollowUpSubmitted or IssueChanged or FollowUpSent or QualityVisitAsked).Select(e => new Waiting(e.Id, e.GetType().Name, f.Id)));
            _saved[f.Id] = FollowUp.Restore(f.Id, f.Version + 1, f.Customer, f.Visit, f.Technician, f.EquipmentOff, f.SplitFrom, f.LinkKey, f.Issues, f.History);
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Waiting>> Waiting(IReadOnlyCollection<string> kinds, CancellationToken cancel) => Task.FromResult<IReadOnlyList<Waiting>>([.. _waiting]);
    public Task Handled(IReadOnlyCollection<Guid> events, CancellationToken cancel) { _waiting.RemoveAll(w => events.Contains(w.Id)); return Task.CompletedTask; }
}
