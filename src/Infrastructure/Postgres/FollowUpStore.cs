using System.Text.Json;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.FollowUps;
using Microsoft.EntityFrameworkCore;
using Action = Domain.FollowUps.Action;

namespace Infrastructure.Postgres;

public sealed class FollowUpStore(DbContextOptions<FollowUpsDb> options) : IFollowUps
{
    public async Task<FollowUp> Get(Guid id, CancellationToken cancel) =>
        (await Read((rows, _) => rows.Where(f => f.Id == id), cancel)).SingleOrDefault() ?? throw new RuleBroken("There is no such follow-up.");

    public async Task<FollowUp?> ByLink(string linkKey, CancellationToken cancel) =>
        (await Read((rows, _) => rows.Where(f => f.LinkKey == linkKey), cancel)).SingleOrDefault();

    public async Task<IReadOnlySet<Guid>> Known(IReadOnlyCollection<Guid> ids, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        return await db.Set<FollowUpRow>().Where(f => ids.Contains(f.Id)).Select(f => f.Id).ToHashSetAsync(cancel);
    }

    public Task<IReadOnlyList<FollowUp>> Open(CancellationToken cancel) => Read((rows, issues) =>
        rows.Where(f => issues.Any(i => i.FollowUpId == f.Id && i.Status != nameof(IssueStatus.Resolved))).OrderBy(f => f.Id), cancel);

    public Task<IReadOnlyList<FollowUp>> Resolved(int most, CancellationToken cancel) => Read((rows, issues) =>
        rows.Where(f => !issues.Any(i => i.FollowUpId == f.Id && i.Status != nameof(IssueStatus.Resolved))).OrderByDescending(f => f.Id).Take(most), cancel);

    public async Task Save(IReadOnlyList<FollowUp> followUps, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        await using var transaction = await db.Database.BeginTransactionAsync(cancel);

        var happened = followUps.SelectMany(f => f.TakeRaised()).ToList();
        foreach (var followUp in followUps)
        {
            if (followUp.Version == 0) { db.Add(Row(followUp)); continue; }
            // Only the version, the visit and the customer's link ever change. It takes the row's lock, so a second save waits here and then finds it has moved
            var now = Row(followUp);
            var moved = await db.Set<FollowUpRow>().Where(f => f.Id == followUp.Id && f.Version == followUp.Version)
                .ExecuteUpdateAsync(set => set.SetProperty(f => f.Version, now.Version)
                    .SetProperty(f => f.VisitSystem, now.VisitSystem).SetProperty(f => f.VisitKind, now.VisitKind).SetProperty(f => f.VisitId, now.VisitId)
                    .SetProperty(f => f.VisitDate, now.VisitDate).SetProperty(f => f.VisitTechnician, now.VisitTechnician)
                    .SetProperty(f => f.LinkKey, now.LinkKey), cancel);
            if (moved == 0) throw new FollowUpMoved();
        }

        // Replaced actions stay, because the history names them
        var actions = followUps.SelectMany(f => f.Actions).Concat(happened.Select(EventRow.ActionIn).OfType<Action>()).Distinct().ToList();
        await Put(db, actions.Select(a => a.Estimate).OfType<Estimate>().Distinct().Select(Row), e => e.Id, cancel);
        await Put(db, actions.Select(Row), a => a.Id, cancel);
        await Put(db, followUps.SelectMany(f => f.Issues.Select((issue, at) => Row(f, issue, at))), i => i.Id, cancel);

        db.AddRange(happened.Select(EventRow.From));
        db.AddRange(happened.SelectMany(e => EventRow.Subjects(e).Select(subject => new HistoryRow(subject, e.Id))));
        await db.SaveChangesAsync(cancel);
        await transaction.CommitAsync(cancel);
    }

    private static async Task Put<T>(FollowUpsDb db, IEnumerable<T> now, Func<T, Guid> id, CancellationToken cancel) where T : class
    {
        var rows = now.ToDictionary(id);
        var stored = await db.Set<T>().Select(r => EF.Property<Guid>(r, "Id")).Where(stored => rows.Keys.Contains(stored)).ToListAsync(cancel);
        db.UpdateRange(stored.Select(s => rows[s]));
        db.AddRange(rows.Keys.Except(stored).Select(s => rows[s]));
    }

    // ---- Reading ---------------------------------------------------------------------------------------------------

    private async Task<IReadOnlyList<FollowUp>> Read(Func<IQueryable<FollowUpRow>, IQueryable<IssueRow>, IQueryable<FollowUpRow>> which, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        // One snapshot, so a follow-up is never read half before and half after someone's save
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancel);

        var rows = await which(db.Set<FollowUpRow>().AsNoTracking(), db.Set<IssueRow>()).ToListAsync(cancel);
        var ids = rows.ConvertAll(f => f.Id);
        var issueRows = await db.Set<IssueRow>().AsNoTracking().Where(i => ids.Contains(i.FollowUpId)).OrderBy(i => i.Position).ToListAsync(cancel);

        var subjects = ids.Concat(issueRows.Select(i => i.Id)).ToList();
        var links = await db.Set<HistoryRow>().AsNoTracking().Where(h => subjects.Contains(h.SubjectId)).ToListAsync(cancel);
        var eventIds = links.Select(h => h.EventId).Distinct().ToList();
        var events = (await db.Set<EventRow>().AsNoTracking().Where(e => eventIds.Contains(e.Id)).ToListAsync(cancel))
            .ToDictionary(e => e.Id, e => (Row: e, Facts: e.Read()));

        var actionIds = issueRows.Select(i => i.ActionId).Concat(events.Values.Select(e => e.Facts.ActionId)).OfType<Guid>().Distinct().ToList();
        var actionRows = await db.Set<ActionRow>().AsNoTracking().Where(a => actionIds.Contains(a.Id)).ToListAsync(cancel);
        var estimateIds = actionRows.Select(a => a.EstimateId).OfType<Guid>().Distinct().ToList();
        var estimates = (await db.Set<EstimateRow>().AsNoTracking().Where(e => estimateIds.Contains(e.Id)).ToListAsync(cancel))
            .ToDictionary(e => e.Id, e => Estimate.Restore(e.Id, From<List<Line>>(e.Lines), e.Edited, e.Outcome is null ? null : From<Outcome>(e.Outcome)));
        var actions = actionRows.ToDictionary(a => a.Id, a => Action.Restore(a.Id, From<CatalogAction>(a.Chosen), Enum.Parse<ActionStatus>(a.Status),
            a.EstimateId is { } estimate ? estimates[estimate] : null, a.Link is null ? null : From<LinkedRecord>(a.Link)));

        var entryIds = issueRows.Select(i => i.CatalogIssueId).Concat(events.Values.SelectMany(e => new[] { e.Facts.Was, e.Facts.Now })).OfType<Guid>().Distinct().ToList();
        var entries = await db.Set<CatalogIssue>().AsNoTracking().Where(i => entryIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancel);

        var issuesOf = issueRows.ToLookup(i => i.FollowUpId, i => Issue.Restore(i.Id,
            new ReportedIssue(i.CatalogIssueId is { } entry ? entries[entry] : null, i.Note, From<List<Photo>>(i.Photos), i.Under is null ? null : From<Place>(i.Under)), Enum.Parse<IssueStatus>(i.Status),
            From<List<CatalogAction>>(i.Matched), i.ActionId is { } action ? actions[action] : null, i.Resolution is null ? null : Enum.Parse<Resolution>(i.Resolution)));
        var linksOf = links.ToLookup(h => h.SubjectId, h => h.EventId);

        return rows.ConvertAll(f =>
        {
            List<Issue> issues = [.. issuesOf[f.Id]];
            var history = issues.Select(i => i.Id).Prepend(f.Id).SelectMany(subject => linksOf[subject]).Distinct().Order().Select(id =>
            {
                var (row, facts) = events[id];
                return row.Event(facts, [.. issues.Where(i => facts.IssueIds?.Contains(i.Id) == true)], actions, entries);
            });
            return FollowUp.Restore(f.Id, f.Version, new(f.CustomerId, f.CustomerName),
                f.VisitId is null ? null : new(new(f.VisitSystem!, f.VisitKind!, f.VisitId), f.VisitDate!.Value, f.VisitTechnician!),
                f.Technician, f.EquipmentOff, f.SplitFrom, f.LinkKey, issues, history);
        });
    }

    // ---- Rows ------------------------------------------------------------------------------------------------------

    private static FollowUpRow Row(FollowUp f) =>
        new(f.Id, f.Version + 1, f.Customer.Id, f.Customer.Name, f.Visit?.Link.System, f.Visit?.Link.Kind, f.Visit?.Link.Id, f.Visit?.Date,
            f.Visit?.Technician, f.Technician, f.EquipmentOff, f.SplitFrom, f.LinkKey);

    private static IssueRow Row(FollowUp f, Issue i, int at) =>
        new(i.Id, f.Id, at, i.Entry?.Id, i.Under is null ? null : To(i.Under), i.Note, To(i.Photos), i.Status.ToString(), i.Resolution?.ToString(), i.Action?.Id, To(i.Matched));

    private static ActionRow Row(Action a) => new(a.Id, To(a.Chosen), a.Status.ToString(), a.Estimate?.Id, a.Link is null ? null : To(a.Link));

    private static EstimateRow Row(Estimate e) => new(e.Id, To(e.Lines), e.Edited, e.Outcome is null ? null : To(e.Outcome));

    private static string To<T>(T value) => JsonSerializer.Serialize(value, EventRow.Json);
    private static T From<T>(string json) => JsonSerializer.Deserialize<T>(json, EventRow.Json)!;
}
