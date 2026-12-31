using Application.Ports;
using Domain.Catalogs;
using Domain.Events;
using Infrastructure.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Infrastructure.Tests;

/// <summary>On a real Postgres. Needs FOLLOWUPS_TEST_DATABASE to name a scratch database: its followups schema is erased.</summary>
[Collection("database")]
public class CatalogStoreTests : IAsyncLifetime
{
    private static readonly string Connection = Environment.GetEnvironmentVariable("FOLLOWUPS_TEST_DATABASE")
        ?? throw new InvalidOperationException("Set FOLLOWUPS_TEST_DATABASE to a scratch database.");
    private static readonly Stamp Office = new("office", new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.FromHours(-5)));

    private static readonly IssueType Equipment = new(Guid.NewGuid(), "Equipment");
    private static readonly Subtype SaltCell = new(Guid.NewGuid(), Equipment.Id, "Salt cell");
    private static readonly DetailsTemplate CleanDetails = new(Guid.NewGuid(), "Clean", [new(Section.WhatsIncluded, "Acid wash\nInspection"), new(Section.WhyItMatters, "It wears the cell")]);
    private static readonly CatalogIssue Calcium = new(Guid.NewGuid(), SaltCell.Id, "Calcium build-up", DetailsId: CleanDetails.Id);
    private static readonly EstimateTemplate CleanLines = new(Guid.NewGuid(), "Clean", [new("Clean", 1, 50, false, new("ION", "item", "5")), new("Acid", 2, 4.25m, true, new("ION", "item", "7"))]);
    private static readonly CatalogAction
        Clean = new(Guid.NewGuid(), "Clean", Template: CleanLines),
        Return = new(Guid.NewGuid(), "Return visit", Tool.CreateQualityControl);

    private readonly CatalogStore _store = new(FollowUpsDb.Options(Connection));

    public async Task InitializeAsync()
    {
        await using var db = new FollowUpsDb(FollowUpsDb.Options(Connection));
        await db.Database.ExecuteSqlRawAsync("drop schema if exists followups cascade");
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task Edit(params CatalogEdit[] edits)
    {
        foreach (var edit in edits)
        {
            var book = await _store.Get(default);
            await _store.Save(book, [book.Edit(edit, Office)], default);
        }
    }

    private Task Fill() => Edit(new SaveType(Equipment), new SaveSubtype(SaltCell), new SaveDetails(CleanDetails), new SaveIssue(Calcium),
        new SaveTemplate(CleanLines), new SaveAction(Clean), new SaveAction(Return), new SetMatches(Calcium.Id, [Clean.Id, Return.Id]));

    [Fact]
    public async Task The_catalogs_come_back_as_they_were_saved()
    {
        await Fill();
        var book = await _store.Get(default);
        Assert.Equal(8, book.Version);
        Assert.Equal(CleanDetails.Sections, book.Issues.DetailsOf(Calcium)!.Sections);
        Assert.Equal([CleanLines], book.Templates);
        Assert.Equal(([Equipment], [SaltCell], [Calcium]), (book.Issues.Types, book.Issues.Subtypes, book.Issues.Issues), Same);
        Assert.Equal([Clean, Return], book.Actions.Actions);
        Assert.Equal([Clean, Return], new Domain.ActionLookup(book.Actions).ActionsFor(Calcium));

        static bool Same((IReadOnlyList<IssueType>, IReadOnlyList<Subtype>, IReadOnlyList<CatalogIssue>) a,
            (IReadOnlyList<IssueType>, IReadOnlyList<Subtype>, IReadOnlyList<CatalogIssue>) b) =>
            a.Item1.SequenceEqual(b.Item1) && a.Item2.SequenceEqual(b.Item2) && a.Item3.SequenceEqual(b.Item3);
    }

    [Fact]
    public async Task Lines_and_matches_can_change_shrink_and_swap_places()
    {
        await Fill();
        await Edit(new SaveTemplate(CleanLines with { Lines = [new("Clean", 1, 60, false, new("ION", "item", "5"))] }), new SetMatches(Calcium.Id, [Return.Id, Clean.Id]));
        var book = await _store.Get(default);
        Assert.Equal([new("Clean", 1, 60, false, new("ION", "item", "5"))], book.Actions.Actions[0].Template!.Lines);
        Assert.Equal([Return.Id, Clean.Id], book.Actions.Matches.Select(m => m.ActionId));
        await Edit(new SetMatches(Calcium.Id, []));
        Assert.Empty((await _store.Get(default)).Actions.Matches);
    }

    [Fact]
    public async Task An_action_can_lose_its_template_and_the_template_be_retired()
    {
        await Fill();
        await Edit(new SaveAction(Clean with { Template = null }), new SaveTemplate(CleanLines with { Retired = true }));
        var book = await _store.Get(default);
        Assert.Null(book.Actions.Actions[0].Template);
        Assert.True(Assert.Single(book.Templates).Retired);
    }

    [Fact]
    public async Task Of_two_edits_from_the_same_version_only_the_first_is_saved()
    {
        var (one, two) = (await _store.Get(default), await _store.Get(default));
        var saves = new[] { (one, "Water"), (two, "Refill") }
            .Select(s => _store.Save(s.Item1, [s.Item1.Edit(new SaveType(new(Guid.NewGuid(), s.Item2)), Office)], default)).ToArray();
        await Assert.ThrowsAsync<CatalogMoved>(() => Task.WhenAll(saves));
        Assert.Single((await _store.Get(default)).Issues.Types);
        Assert.Equal(1L, await Scalar("select count(*) from followups.event"));
    }

    [Fact]
    public async Task Every_save_leaves_its_event_waiting_with_who_when_and_what()
    {
        await Edit(new SaveType(Equipment));
        Assert.Equal("CatalogChanged office 2026-12-29 15:00 SaveType Equipment", await Scalar("""
            select concat_ws(' ', kind, by, to_char(at at time zone 'utc', 'YYYY-MM-DD HH24:MI'), data->>'edit', data#>>'{change,type,name}')
            from followups.event where handled_at is null
            """));
    }

    [Fact]
    public async Task A_details_photo_comes_back_as_it_was_added()
    {
        var (store, photo) = (new DetailsPhotoStore(FollowUpsDb.Options(Connection)), new DetailsPhoto(Guid.NewGuid(), [0xFF, 0xD8, 0xFF, 1]));
        await store.Add(photo, Office, default);
        Assert.Equal(photo.Jpeg, (await store.Get(photo.Id, default))!.Jpeg);
        Assert.Null(await store.Get(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Whats_included_written_before_formatting_becomes_bullets()
    {
        await using var db = new FollowUpsDb(FollowUpsDb.Options(Connection));
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("DetailsTemplates");
        await Edit(new SaveDetails(CleanDetails));
        await migrator.MigrateAsync();
        Assert.Equal(["- Acid wash\n- Inspection", "It wears the cell"], (await _store.Get(default)).Issues.Details.Single().Sections.Select(s => s.Text));
    }

    [Fact]
    public async Task The_migrations_match_the_model()
    {
        await using var db = new FollowUpsDb(FollowUpsDb.Options(Connection));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static async Task<object?> Scalar(string sql)
    {
        await using var source = NpgsqlDataSource.Create(Connection);
        await using var command = source.CreateCommand(sql);
        return await command.ExecuteScalarAsync();
    }
}
