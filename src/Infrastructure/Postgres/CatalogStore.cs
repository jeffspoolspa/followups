using System.Text.Json;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.Events;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Postgres;

public sealed class CatalogStore(DbContextOptions<FollowUpsDb> options) : ICatalogs
{
    public async Task<CatalogBook> Get(CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        // One snapshot, so the version always belongs to the rows read with it
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancel);
        return await Read(db, cancel);
    }

    public async Task Save(CatalogBook book, IReadOnlyList<DomainEvent> happened, CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        await using var transaction = await db.Database.BeginTransactionAsync(cancel);

        // Takes the row's lock, so a second save waits here and then finds the version has moved
        var moved = await db.Set<CatalogVersionRow>().Where(v => v.Version == book.Version)
            .ExecuteUpdateAsync(set => set.SetProperty(v => v.Version, v => v.Version + 1), cancel);
        if (moved == 0) throw new CatalogMoved();

        var stored = await Read(db, cancel);
        Put(db, stored.Issues.Types, book.Issues.Types, t => t.Id);
        Put(db, stored.Issues.Subtypes, book.Issues.Subtypes, s => s.Id);
        Put(db, [.. stored.Issues.Details.Select(Row)], [.. book.Issues.Details.Select(Row)], d => d.Id);
        Put(db, stored.Issues.Issues, book.Issues.Issues, i => i.Id);

        Put(db, [.. stored.Actions.Actions.Select(Row)], [.. book.Actions.Actions.Select(Row)], a => a.Id);
        Replace(db, stored.Actions.Matches, book.Actions.Matches, m => (m.IssueId, m.ActionId));

        Put(db, [.. stored.Templates.Select(Row)], [.. book.Templates.Select(Row)], t => t.Id);
        Replace(db, stored.Templates.SelectMany(LineRows), book.Templates.SelectMany(LineRows), l => (l.TemplateId, l.Position));

        db.AddRange(happened.Select(EventRow.From));
        await db.SaveChangesAsync(cancel);
        await transaction.CommitAsync(cancel);
    }

    private static async Task<CatalogBook> Read(FollowUpsDb db, CancellationToken cancel)
    {
        var version = await db.Set<CatalogVersionRow>().AsNoTracking().SingleAsync(cancel);
        var types = await db.Set<IssueType>().AsNoTracking().OrderBy(t => t.Name).ToListAsync(cancel);
        var subtypes = await db.Set<Subtype>().AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancel);
        var issues = await db.Set<CatalogIssue>().AsNoTracking().OrderBy(i => i.Name).ToListAsync(cancel);
        var details = (await db.Set<DetailsTemplateRow>().AsNoTracking().OrderBy(d => d.Name).ToListAsync(cancel))
            .ConvertAll(d => new DetailsTemplate(d.Id, d.Name, JsonSerializer.Deserialize<List<DetailsSection>>(d.Sections, EventRow.Json)!, d.Retired));
        var actions = await db.Set<CatalogActionRow>().AsNoTracking().OrderBy(a => a.Name).ToListAsync(cancel);
        var matches = await db.Set<Match>().AsNoTracking().OrderBy(m => m.Rank).ToListAsync(cancel);
        var templateLines = (await db.Set<EstimateTemplateLineRow>().AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancel)).ToLookup(l => l.TemplateId);
        var templates = (await db.Set<EstimateTemplateRow>().AsNoTracking().OrderBy(t => t.Name).ToListAsync(cancel))
            .ConvertAll(t => new EstimateTemplate(t.Id, t.Name, [.. templateLines[t.Id].Select(l => new Line(l.Item, l.Quantity, l.Price, l.Taxed, l.Listed is null ? null : JsonSerializer.Deserialize<LinkedRecord>(l.Listed, EventRow.Json)))], t.Retired));

        return new CatalogBook(
            new IssueCatalog(types, subtypes, issues, details),
            new ActionCatalog(
                actions.Select(a => new CatalogAction(a.Id, a.Name, a.Tool, templates.Find(t => t.Id == a.TemplateId), a.Retired)),
                matches),
            templates,
            version.Version);
    }

    private static CatalogActionRow Row(CatalogAction a) => new(a.Id, a.Name, a.Tool, a.Template?.Id, a.Retired);

    private static DetailsTemplateRow Row(DetailsTemplate d) => new(d.Id, d.Name, JsonSerializer.Serialize(d.Sections, EventRow.Json), d.Retired);

    private static EstimateTemplateRow Row(EstimateTemplate t) => new(t.Id, t.Name, t.Retired);

    private static IEnumerable<EstimateTemplateLineRow> LineRows(EstimateTemplate t) =>
        t.Lines.Select((l, at) => new EstimateTemplateLineRow(t.Id, at, l.Item, l.Quantity, l.Price, l.Taxed, l.Listed is null ? null : JsonSerializer.Serialize(l.Listed, EventRow.Json)));

    /// <summary>Adds what is new and updates what changed. Catalog rows are never deleted.</summary>
    private static void Put<T>(FollowUpsDb db, IReadOnlyList<T> stored, IReadOnlyList<T> now, Func<T, Guid> key) where T : class
    {
        var before = stored.ToDictionary(key);
        foreach (var row in now)
            if (!before.TryGetValue(key(row), out var was)) db.Add(row);
            else if (!was.Equals(row)) db.Update(row);
    }

    /// <summary>The same for lines and matches, which also go away.</summary>
    private static void Replace<T, TKey>(FollowUpsDb db, IEnumerable<T> stored, IEnumerable<T> now, Func<T, TKey> key)
        where T : class where TKey : notnull
    {
        var before = stored.ToDictionary(key);
        foreach (var row in now)
            if (!before.Remove(key(row), out var was)) db.Add(row);
            else if (!was.Equals(row)) db.Update(row);
        db.RemoveRange(before.Values);
    }
}
