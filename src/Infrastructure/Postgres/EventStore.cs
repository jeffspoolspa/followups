using Application.Ports;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Postgres;

public sealed class EventStore(DbContextOptions<FollowUpsDb> options) : IEvents
{
    public async Task<IReadOnlyList<Waiting>> Waiting(IReadOnlyCollection<string> kinds, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        var rows = await db.Set<EventRow>().AsNoTracking().Where(e => e.HandledAt == null && kinds.Contains(e.Kind)).OrderBy(e => e.Id).ToListAsync(cancel);
        var facts = rows.ToDictionary(r => r.Id, r => r.Read());

        // An issue may have moved to another follow-up since, so ask where it is now
        var issueIds = facts.Values.SelectMany(f => f.IssueIds ?? []).Distinct().ToList();
        var on = await db.Set<IssueRow>().AsNoTracking().Where(i => issueIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.FollowUpId, cancel);
        return [.. rows.Select(r => new Waiting(r.Id, r.Kind, facts[r.Id].FollowUpId ?? (facts[r.Id].IssueIds is [var first, ..] ? on[first] : null)))];
    }

    public async Task Handled(IReadOnlyCollection<Guid> events, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        await db.Set<EventRow>().Where(e => events.Contains(e.Id)).ExecuteUpdateAsync(set => set.SetProperty(e => e.HandledAt, DateTimeOffset.UtcNow), cancel);
    }
}
