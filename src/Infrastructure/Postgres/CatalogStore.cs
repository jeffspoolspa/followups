using System.Text.Json;
using System.Text.Json.Serialization;
using Application.Ports;
using Domain.Catalogs;
using Domain.Events;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Postgres;

public sealed class CatalogStore(DbContextOptions<FollowUpsDb> options) : ICatalogs
{
    private const string WorkOrder = "CreateWorkOrder", ReturnVisit = "BookReturnVisit";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public async Task<CatalogBook> Get(CancellationToken cancel)
    {
        await using var db = new FollowUpsDb(options);
        // One snapshot, so the version always belongs to the rows read with it
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, cancel);
        return await Read(db, cancel);
    }

    public async Task Save(CatalogBook book, DomainEvent happened, CancellationToken cancel)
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
        Put(db, stored.Issues.Issues, book.Issues.Issues, i => i.Id);

        Put(db, [.. stored.Actions.Actions.Select(Row)], [.. book.Actions.Actions.Select(Row)], a => a.Id);
        Replace(db, stored.Actions.Actions.SelectMany(LineRows), book.Actions.Actions.SelectMany(LineRows), l => (l.ActionId, l.Position));
        Replace(db, stored.Actions.Matches, book.Actions.Matches, m => (m.IssueId, m.ActionId));

        Put(db, [.. stored.Templates.Select(Row)], [.. book.Templates.Select(Row)], t => t.Id);
        Replace(db, stored.Templates.SelectMany(LineRows), book.Templates.SelectMany(LineRows), l => (l.TemplateId, l.Position));

        db.Add(Row(happened));
        await db.SaveChangesAsync(cancel);
        await transaction.CommitAsync(cancel);
    }

    private static async Task<CatalogBook> Read(FollowUpsDb db, CancellationToken cancel)
    {
        var version = await db.Set<CatalogVersionRow>().AsNoTracking().SingleAsync(cancel);
        var types = await db.Set<IssueType>().AsNoTracking().OrderBy(t => t.Name).ToListAsync(cancel);
        var subtypes = await db.Set<Subtype>().AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancel);
        var issues = await db.Set<CatalogIssue>().AsNoTracking().OrderBy(i => i.Name).ToListAsync(cancel);
        var actions = await db.Set<CatalogActionRow>().AsNoTracking().OrderBy(a => a.Name).ToListAsync(cancel);
        var actionLines = (await db.Set<CatalogActionLineRow>().AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancel)).ToLookup(l => l.ActionId);
        var matches = await db.Set<Match>().AsNoTracking().OrderBy(m => m.Rank).ToListAsync(cancel);
        var templates = await db.Set<EstimateTemplateRow>().AsNoTracking().OrderBy(t => t.Name).ToListAsync(cancel);
        var templateLines = (await db.Set<EstimateTemplateLineRow>().AsNoTracking().OrderBy(l => l.Position).ToListAsync(cancel)).ToLookup(l => l.TemplateId);

        return new CatalogBook(
            new IssueCatalog(types, subtypes, issues),
            new ActionCatalog(
                actions.Select(a => new CatalogAction(
                    a.Id, a.Name, a.Pricing, [.. actionLines[a.Id].Select(l => new Line(l.Item, l.Quantity, l.Price))], a.ApprovedBy,
                    a.Procedure switch
                    {
                        WorkOrder => new CreateWorkOrder(a.OwnWorkOrder),
                        ReturnVisit => new BookReturnVisit(),
                        _ => throw new InvalidOperationException($"No procedure is called {a.Procedure}."),
                    },
                    a.WhenDone, a.Retired)),
                matches),
            templates.Select(t => new EstimateTemplate(t.Id, t.Name, [.. templateLines[t.Id].Select(l => new Line(l.Item, l.Quantity, l.Price))], t.Retired)),
            version.Version);
    }

    private static CatalogActionRow Row(CatalogAction a) => new(
        a.Id, a.Name, a.Pricing, a.ApprovedBy, a.Procedure is CreateWorkOrder ? WorkOrder : ReturnVisit,
        a.Procedure is CreateWorkOrder { OwnWorkOrder: true }, a.WhenDone, a.Retired);

    private static EstimateTemplateRow Row(EstimateTemplate t) => new(t.Id, t.Name, t.Retired);

    private static IEnumerable<CatalogActionLineRow> LineRows(CatalogAction a) =>
        a.Lines.Select((l, at) => new CatalogActionLineRow(a.Id, at, l.Item, l.Quantity, l.Price));

    private static IEnumerable<EstimateTemplateLineRow> LineRows(EstimateTemplate t) =>
        t.Lines.Select((l, at) => new EstimateTemplateLineRow(t.Id, at, l.Item, l.Quantity, l.Price));

    private static EventRow Row(DomainEvent happened)
    {
        object data = happened switch
        {
            CatalogChanged e => new { edit = e.Edit.GetType().Name, change = (object)e.Edit },
            EstimateTemplateSaved e => e.Template,
            _ => throw new ArgumentOutOfRangeException(nameof(happened), $"{happened.GetType().Name} doesn't happen to a catalog."),
        };
        return new(happened.Id, happened.GetType().Name, happened.Stamp.At.ToUniversalTime(), happened.Stamp.By, JsonSerializer.Serialize(data, Json));
    }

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
