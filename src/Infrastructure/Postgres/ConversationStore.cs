using Application.Ports;
using Domain.FollowUps;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Postgres;

public sealed class ConversationStore(DbContextOptions<FollowUpsDb> options) : IConversations
{
    public async Task<IReadOnlyDictionary<Guid, Conversation>> Of(IReadOnlyCollection<Guid> followUpIds, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        var rows = await db.Set<ConversationRow>().AsNoTracking().Where(c => followUpIds.Contains(c.FollowUpId)).ToListAsync(cancel);
        var found = followUpIds.ToDictionary(id => id, id => new Conversation(id));
        foreach (var row in rows)
        {
            var way = Enum.Parse<Way>(row.Way);
            if (row.HeardAt is { } heard) found[row.FollowUpId].Heard(way, heard);
            if (row.SeenAt is { } seen) found[row.FollowUpId].Seen(way, seen);
        }
        return found;
    }

    public async Task Save(Conversation conversation, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        await using var transaction = await db.Database.BeginTransactionAsync(cancel);
        // Always in the same order, so two saves at once can't hold each other up
        foreach (var way in conversation.LastHeard.Keys.Union(conversation.LastSeen.Keys).Order())
        {
            DateTimeOffset? heard = conversation.LastHeard.TryGetValue(way, out var h) ? h.ToUniversalTime() : null, seen = conversation.LastSeen.TryGetValue(way, out var s) ? s.ToUniversalTime() : null;
            await db.Database.ExecuteSqlAsync($"""
                insert into followups.conversation as was (follow_up_id, way, heard_at, seen_at) values ({conversation.FollowUpId}, {way.ToString()}, {heard}, {seen})
                on conflict (follow_up_id, way) do update set heard_at = greatest(was.heard_at, excluded.heard_at), seen_at = greatest(was.seen_at, excluded.seen_at)
                """, cancel);
        }
        await transaction.CommitAsync(cancel);
    }
}
