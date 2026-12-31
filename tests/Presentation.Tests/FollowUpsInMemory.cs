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
            _waiting.AddRange(f.TakeRaised().Where(e => e is FollowUpSubmitted or IssueChanged or FollowUpSent or ActionStarted or ActionProposed or EstimateEdited or EstimateApproved or WorkOrderAsked).Select(e => new Waiting(e.Id, e.GetType().Name, f.Id)));
            _saved[f.Id] = FollowUp.Restore(f.Id, f.Version + 1, f.Customer, f.Visit, f.Technician, f.EquipmentOff, f.SplitFrom, f.LinkKey, f.Issues, f.History);
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Waiting>> Waiting(IReadOnlyCollection<string> kinds, CancellationToken cancel) => Task.FromResult<IReadOnlyList<Waiting>>([.. _waiting.Where(w => kinds.Contains(w.Kind))]);
    public Task Handled(IReadOnlyCollection<Guid> events, CancellationToken cancel) { _waiting.RemoveAll(w => events.Contains(w.Id)); return Task.CompletedTask; }
}

internal sealed class WorkOrdersInMemory : IWorkOrders
{
    public List<ListedWorkOrder> Has { get; } = [];
    public int Made { get; private set; }
    public string? Refuses { get; set; }
    public WorkStage? LastStage { get; private set; }

    public Task<IReadOnlyList<ListedWorkOrder>> Find(Customer customer, DateOnly since, CancellationToken cancel) => Task.FromResult<IReadOnlyList<ListedWorkOrder>>(Has);
    public Task<Made> Make(Guid key, NewWorkOrder order, CancellationToken cancel)
    {
        LastStage = order.Stage;
        return Task.FromResult(Refuses is { } why ? new Made(null, why) : new Made(new("ION", "work order", $"{++Made}00"), null));
    }
    public Task<Accepted> Accept(Guid key, LinkedRecord estimate, CancellationToken cancel) => Task.FromResult(new Accepted(50, null));
}

internal sealed class ConversationsInMemory : IConversations
{
    private readonly Dictionary<Guid, Conversation> _saved = [];
    public Task<IReadOnlyDictionary<Guid, Conversation>> Of(IReadOnlyCollection<Guid> followUpIds, CancellationToken cancel) =>
        Task.FromResult<IReadOnlyDictionary<Guid, Conversation>>(followUpIds.ToDictionary(id => id, id => _saved.GetValueOrDefault(id) ?? new(id)));
    public Task Save(Conversation conversation, CancellationToken cancel) { _saved[conversation.FollowUpId] = conversation; return Task.CompletedTask; }
}
