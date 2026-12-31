using Application;
using Application.FollowUps;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;
using Infrastructure.Postgres;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Tests;

/// <summary>The workflows on a real Postgres, so what they save is what the next one reads.</summary>
[Collection("database")]
public class FollowUpStoreTests : IAsyncLifetime
{
    private static readonly string Connection = Environment.GetEnvironmentVariable("FOLLOWUPS_TEST_DATABASE")!;
    private static readonly Stamp Office = new("office", new DateTimeOffset(2026, 12, 29, 15, 0, 0, TimeSpan.Zero));

    private static readonly IssueType Equipment = new(Guid.NewGuid(), "Equipment");
    private static readonly Subtype SaltCell = new(Guid.NewGuid(), Equipment.Id, "Salt cell");
    private static readonly CatalogIssue
        Calcium = new(Guid.NewGuid(), SaltCell.Id, "Calcium build-up"),
        Light = new(Guid.NewGuid(), SaltCell.Id, "Check cell light on"),
        Cracked = new(Guid.NewGuid(), SaltCell.Id, "Cracked"),
        Old = new(Guid.NewGuid(), SaltCell.Id, "Getting old", NeedsAction: false);
    private static readonly EstimateTemplate CleanLines = new(Guid.NewGuid(), "Clean", [new("Clean", 1, 50, false, new("ION", "item", "7"))]);
    private static readonly CatalogAction Clean = new(Guid.NewGuid(), "Clean", Template: CleanLines), Replace = new(Guid.NewGuid(), "Replace the cell");

    private readonly CatalogStore _catalogs = new(FollowUpsDb.Options(Connection));
    private readonly FollowUpStore _followUps = new(FollowUpsDb.Options(Connection));
    private readonly EventStore _events = new(FollowUpsDb.Options(Connection));
    private readonly MessagesInMemory _messages = new();
    private readonly VisitsInMemory _visits = new();
    private readonly OrdersInMemory _orders = new();
    private readonly StartsOn _starts;
    private readonly ReviewFollowUp _review;

    public FollowUpStoreTests()
    {
        _starts = new(_events, new(_followUps, _catalogs, TimeProvider.System), new(_followUps, _catalogs, TimeProvider.System), new(_followUps, _catalogs, _messages, TimeProvider.System),
            new(_followUps, _orders, _visits, _visits, TimeProvider.System), new(_followUps, _orders, TimeProvider.System));
        _review = new(_followUps, _catalogs);
    }

    public async Task InitializeAsync()
    {
        await using var db = new FollowUpsDb(FollowUpsDb.Options(Connection));
        await db.Database.ExecuteSqlRawAsync("drop schema if exists followups cascade");
        await db.Database.MigrateAsync();
        await Edit(new SaveType(Equipment), new SaveSubtype(SaltCell), new SaveIssue(Calcium), new SaveIssue(Light), new SaveIssue(Cracked), new SaveIssue(Old),
            new SaveTemplate(CleanLines), new SaveAction(Clean), new SaveAction(Replace),
            new SetMatches(Calcium.Id, [Clean.Id, Replace.Id]), new SetMatches(Light.Id, [Clean.Id]));
        await _starts.Run();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task Edit(params CatalogEdit[] edits)
    {
        var book = await _catalogs.Get(default);
        await _catalogs.Save(book, [.. edits.Select(e => book.Edit(e, Office))], default);
    }

    private async Task<FollowUp> Submit(params CatalogIssue[] issues)
    {
        var id = await new SubmitFollowUp(_followUps, _catalogs).Run(new(new("1", "Pat"), Dec28, "Alex", true,
            [.. issues.Select(i => new Found(i.Id, "Note", [new("photo")]))]), Office);
        await _starts.Run();
        return await _followUps.Get(id, default);
    }

    private static readonly Visit Dec28 = new(new("ION", "calendar entry", "9"), new DateOnly(2026, 12, 28), "Alex");

    private static string[] Said(FollowUp followUp) => [.. followUp.Timeline.Select(e => e.GetType().Name)];
    private static Opened Now(FollowUp followUp) => new(followUp.Id, followUp.Version);

    [Fact]
    public async Task A_submission_comes_back_with_its_actions_proposed_and_shared()
    {
        var followUp = await Submit(Calcium, Light, Old);
        Assert.Equal((new Customer("1", "Pat"), Dec28, "Alex", true, IssueStatus.ToReview),
            (followUp.Customer, followUp.Visit, followUp.Technician, followUp.EquipmentOff, followUp.Status));
        Assert.Equal([Calcium, Light, Old], followUp.Issues.Select(i => i.Entry));
        Assert.All(followUp.Issues, i => Assert.Equal(("Note", new Photo("photo")), (i.Note, Assert.Single(i.Photos))));
        Assert.Equal([Clean, Replace], followUp.Issues[0].Matched);
        Assert.Same(followUp.Issues[0].Action, followUp.Issues[1].Action);
        Assert.Equal(50, Assert.Single(followUp.Actions).Estimate!.Total);
        Assert.Equal(Resolution.NoActionNeeded, followUp.Issues[2].Resolution);
        Assert.Equal(["FollowUpSubmitted", "IssueResolved", "ActionProposed"], Said(followUp));
        Assert.Equal(Office, followUp.Timeline[0].Stamp);
        Assert.Empty(await _events.Waiting(["FollowUpSubmitted"], default));
    }

    [Fact]
    public async Task An_issue_the_catalog_lacks_is_kept_until_it_is_added_and_linked()
    {
        var id = await new SubmitFollowUp(_followUps, _catalogs).Run(new(new("1", "Pat"), Dec28, "Alex", false,
            [new(null, "Two inches long", [], Equipment.Id, SaltCell.Id, "Cracked housing"), new(null, "", [], Label: "Gate locked")]), Office);
        await _starts.Run();
        var followUp = await _followUps.Get(id, default);
        Assert.All(followUp.Issues, i => Assert.True(i.NeedsLink));
        Assert.Equal([new Other("Cracked housing", Equipment.Id, SaltCell.Id), new Other("Gate locked", null, null)], followUp.Issues.Select(i => i.Other));

        var add = new AddIssueToCatalog(_followUps, _catalogs);
        await Assert.ThrowsAsync<RuleBroken>(() => add.Run(Now(followUp), followUp.Issues[0].Id, new(new(Equipment.Id, ""), new(SaltCell.Id, ""), "cracked"), Office));
        await add.Run(Now(followUp), followUp.Issues[1].Id, new(new(null, "Access"), new(null, "Gate"), " Locked "), Office);
        await _starts.Run();
        followUp = await _followUps.Get(id, default);
        await _review.Correct(Now(followUp), followUp.Issues[0].Id, Calcium.Id, Office);
        await _starts.Run();

        followUp = await _followUps.Get(id, default);
        Assert.Equal(("Clean", "Locked", true), (followUp.Issues[0].Action!.Chosen.Name, followUp.Issues[1].Name, followUp.Issues[1].NeedsMatch));
        Assert.All(followUp.Timeline.OfType<Domain.Events.IssueChanged>(), e => Assert.Null(e.Was));
        Assert.Equal(["Equipment", "Access"], (await _catalogs.Get(default)).Issues.Types.Select(t => t.Name).OrderDescending());
    }

    [Fact]
    public async Task A_linked_visit_is_kept_and_can_be_replaced()
    {
        var followUp = await Submit(Calcium);
        var right = new Visit(new("ION", "calendar entry", "10"), new DateOnly(2026, 12, 29), "Sam");
        followUp.LinkVisit(right, Office);
        await _followUps.Save([followUp], default);
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal((right, right), (followUp.Visit, followUp.History.OfType<Domain.Events.VisitLinked>().Single().Visit));
    }

    [Fact]
    public async Task Every_review_step_is_kept_with_its_history()
    {
        var followUp = await Submit(Calcium, Light);
        await new EditEstimate(_followUps).Run(Now(followUp), followUp.Actions[0].Id, [new("Clean", 1, 60, true, new("ION", "item", "7"))], Office);
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal((60, true), (followUp.Actions[0].Estimate!.Total, followUp.Actions[0].Estimate!.Edited));

        await _review.Correct(Now(followUp), followUp.Issues[1].Id, Cracked.Id, Office);
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Null(followUp.Issues[1].Action);
        await Edit(new SetMatches(Cracked.Id, [Replace.Id]));
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal((60, "Replace the cell"), (followUp.Issues[0].Action!.Estimate!.Total, followUp.Issues[1].Action!.Chosen.Name));

        await _review.Dismiss(Now(followUp), followUp.Issues[1].Id, Office);
        followUp = await _followUps.Get(followUp.Id, default);
        await _review.Reopen(Now(followUp), followUp.Issues[1].Id, Office);
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal((IssueStatus.ToReview, null, "Replace the cell"), (followUp.Issues[1].Status, followUp.Issues[1].Resolution, followUp.Issues[1].Action!.Chosen.Name));
        Assert.Equal(["FollowUpSubmitted", "ActionProposed", "EstimateEdited", "IssueChanged", "ActionProposed", "IssueResolved", "IssueReopened"],
            followUp.Timeline.OrderBy(e => e.Id).Select(e => e.GetType().Name));
        var changed = Assert.Single(followUp.Issues[1].History.OfType<IssueChanged>());
        Assert.Equal((Light, Cracked), (changed.Was, changed.Now));
    }

    [Fact]
    public async Task An_office_note_is_read_back_as_written()
    {
        var followUp = await Submit(Calcium);
        followUp.AddNote(" Left a message\nCalling again Friday ", Office);
        await _followUps.Save([followUp], default);

        var note = Assert.Single((await _followUps.Get(followUp.Id, default)).History.OfType<NoteAdded>());
        Assert.Equal(("Left a message\nCalling again Friday", Office.By), (note.Text, note.Stamp.By));
    }

    [Fact]
    public async Task A_split_moves_issues_with_their_history_and_a_later_event_finds_them()
    {
        var followUp = await Submit(Calcium, Light);
        var (moved, stayed) = (followUp.Issues[1].Id, followUp.Issues[0].Id);
        await _review.Correct(Now(followUp), moved, Calcium.Id, Office);   // its event still waits when it is split off
        followUp = await _followUps.Get(followUp.Id, default);
        var id = await new SplitFollowUp(_followUps).Run(Now(followUp), [moved], Office);
        await _starts.Run();

        var (was, split) = (await _followUps.Get(followUp.Id, default), await _followUps.Get(id, default));
        Assert.Equal((stayed, moved, was.Id), (Assert.Single(was.Issues).Id, Assert.Single(split.Issues).Id, split.SplitFrom!.Value));
        Assert.Equal("Clean", split.Issues[0].Action!.Chosen.Name);
        Assert.NotEqual(was.Actions[0].Id, split.Actions[0].Id);
        Assert.IsType<FollowUpSplit>(split.History[0]);
        Assert.Contains("ActionProposed", Said(split));
        Assert.Contains("FollowUpSplit", Said(was));
        Assert.Equal([was.Id, id], (await _followUps.Open(default)).Select(f => f.Id));
    }

    [Fact]
    public async Task A_catalog_change_reaches_only_what_it_changes()
    {
        var (clean, cracked) = (await Submit(Calcium), await Submit(Cracked));
        await Edit(new SaveTemplate(CleanLines with { Lines = [new("Clean", 1, 75, false, new("ION", "item", "7"))] }));
        await _starts.Run();
        Assert.Equal(75, (await _followUps.Get(clean.Id, default)).Actions[0].Estimate!.Total);
        Assert.Equal(cracked.Version, (await _followUps.Get(cracked.Id, default)).Version);

        var again = await _followUps.Get(clean.Id, default);
        await Edit(new SaveType(new(Guid.NewGuid(), "Water")));
        await _starts.Run();
        Assert.Equal((again.Version, again.Actions[0].Id), ((await _followUps.Get(clean.Id, default)).Version, (await _followUps.Get(clean.Id, default)).Actions[0].Id));
    }

    [Fact]
    public async Task Of_two_changes_from_the_same_page_only_the_first_is_saved()
    {
        var followUp = await Submit(Calcium, Light);
        var saves = followUp.Issues.Select(i => _review.Dismiss(Now(followUp), i.Id, Office)).ToArray();
        await Assert.ThrowsAsync<FollowUpMoved>(() => Task.WhenAll(saves));
        Assert.Single((await _followUps.Get(followUp.Id, default)).Issues, i => i.Status == IssueStatus.Resolved);
    }

    [Fact]
    public async Task A_resolved_follow_up_leaves_the_open_ones()
    {
        var followUp = await Submit(Calcium);
        await _review.Dismiss(Now(followUp), followUp.Issues[0].Id, Office);
        Assert.Empty(await _followUps.Open(default));
        Assert.IsType<FollowUpResolved>(Assert.Single(await _followUps.Resolved(10, default)).History[^1]);
        await Assert.ThrowsAsync<RuleBroken>(() => _followUps.Get(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Sending_emails_once_and_the_link_takes_every_answer_at_once()
    {
        var submission = new Submission(new("7", "SAMPLE, PAT"), null, "Alex", false, [new(Calcium.Id, "", []), new(Light.Id, "", [])]);
        var id = await new SubmitFollowUp(_followUps, _catalogs).Run(submission, Office);
        await _starts.Run();
        var send = new SendToCustomer(_followUps, _messages);
        await send.Run(new(id, (await _followUps.Get(id, default)).Version), new("pat@example.com", "912-555-0142"), Office);

        _messages.Down = true;
        await Assert.ThrowsAsync<AggregateException>(() => _starts.Run());
        _messages.Down = false;
        await _starts.Run();
        await _starts.Run();
        var (key, to, notice, link) = Assert.Single(_messages.Sent);
        Assert.Equal((key, "(912) 555-0142", link), Assert.Single(_messages.Texts));   // it went once, though the email was down
        var sent = await _followUps.Get(id, default);
        Assert.Equal((sent.History.OfType<FollowUpSent>().Single().Id, "pat@example.com", sent.LinkKey), (key, to, link));
        Assert.Equal(IssueStatus.WaitingOnCustomer, sent.Status);
        Assert.True(link.Length > 40);

        var record = new RecordOutcome(_followUps, _catalogs);
        var action = Assert.Single(notice.Items).ActionId;
        await Assert.ThrowsAsync<NoSuchLink>(() => record.ByLink("guess", [action], [], Office.At));
        await Assert.ThrowsAsync<RuleBroken>(() => record.ByLink(link, [], [], Office.At));
        await record.ByLink(link, [], [action], Office.At);
        var answered = await _followUps.Get(id, default);
        Assert.Equal(IssueStatus.Resolved, answered.Status);
        var outcome = answered.Actions[0].Estimate!.Outcome!;
        Assert.Equal((Answer.Denied, RecordOutcome.Customer, Channel.Link), (outcome.Answer, outcome.By, outcome.How));
        Assert.Equal($"Salt cell. Reported: Calcium build-up, check cell light on. Recommended: Clean, $50.00.\n{Notice.Handling(1)}", outcome.Shown);
        await Assert.ThrowsAsync<RuleBroken>(() => record.ByLink(link, [action], [], Office.At));   // the link has nothing left to answer

        await _review.Reopen(new(id, answered.Version), answered.Issues[0].Id, Office);
        answered = await _followUps.Get(id, default);
        Assert.Equal((IssueStatus.WaitingOnCustomer, null), (answered.Status, answered.Actions[0].Estimate!.Outcome));
        Assert.Equal(outcome, answered.Issues[0].History.OfType<EstimateDenied>().Single().Outcome);   // still there to cite
        await record.ByPhone(new(id, answered.Version), action, Answer.Approved, Office);
        Assert.Equal((IssueStatus.InProgress, Answer.Approved), ((await _followUps.Get(id, default)).Status, Assert.Single((await new OpenLink(_followUps, _catalogs).Run(link)).Items).Answer));
    }

    [Fact]
    public async Task A_reply_shows_until_it_is_seen_and_an_answer_is_kept_without_its_words()
    {
        var submitted = await Submit(Calcium);
        var id = submitted.Id;
        var (conversations, talk) = (new ConversationStore(FollowUpsDb.Options(Connection)), new TalkInMemory());
        var check = new CheckReplies(_followUps, conversations, talk);
        async Task<bool> Replied() => (await conversations.Of([id], default))[id].Replied;

        await check.Run();
        Assert.Empty(talk.Asked);   // not sent, so there is nobody to hear from
        await new SendToCustomer(_followUps, _messages).Run(Now(await _followUps.Get(id, default)), new("pat@example.com", "912-555-0142"), Office);
        await check.Run();
        Assert.False(await Replied());

        var at = Office.At.AddMinutes(5);
        talk.Replies[Way.Text] = new("t1", at, null);
        talk.Down = Way.Email;
        await Assert.ThrowsAsync<AggregateException>(() => check.Run());
        Assert.True(await Replied());   // email being down doesn't hide the text

        var see = new SeeReplies(_followUps, conversations);
        await see.Run(id, new Dictionary<Way, DateTimeOffset> { [Way.Text] = at.AddMinutes(-1) });
        Assert.True(await Replied());   // it came after the page was read
        await see.Run(id, new Dictionary<Way, DateTimeOffset> { [Way.Text] = at });
        Assert.False(await Replied());

        talk.Down = null;
        talk.Replies[Way.Email] = new("e1", at.AddMinutes(-2), "Items");
        await check.Run();
        Assert.True(await Replied());   // an email that turned up late is still new

        var write = new WriteMessage(_followUps, _messages, talk);
        var message = Guid.NewGuid();
        await write.Run(id, message, Way.Email, " Thursday ", Office);
        await write.Run(id, message, Way.Email, " Thursday ", Office);
        Assert.Equal((message, Way.Email, "pat@example.com", "Thursday", "e1"), talk.Wrote[0]);
        Assert.Equal((message, Way.Email, Office), Assert.Single((await _followUps.Get(id, default)).History.OfType<MessageWritten>().Select(e => (e.MessageId, e.Way, e.Stamp))));

        foreach (var ended in new[] { Delivery.Refused, Delivery.Unsure })
        {
            talk.Ends = ended;
            await Assert.ThrowsAsync<RuleBroken>(() => write.Run(id, Guid.NewGuid(), Way.Text, "Hi", Office));
        }
        Assert.Single((await _followUps.Get(id, default)).History.OfType<MessageWritten>());
    }

    [Fact]
    public async Task A_message_that_went_is_kept_though_someone_saved_meanwhile()
    {
        var id = (await Submit(Calcium)).Id;
        await new SendToCustomer(_followUps, _messages).Run(Now(await _followUps.Get(id, default)), new("pat@example.com"), Office);
        var talk = new TalkInMemory { Meanwhile = async () => await new AddNote(_followUps).Run(Now(await _followUps.Get(id, default)), "Called", Office) };
        await new WriteMessage(_followUps, _messages, talk).Run(id, Guid.NewGuid(), Way.Email, "Hi", Office);
        var history = (await _followUps.Get(id, default)).History;
        Assert.Single(history.OfType<MessageWritten>());
        Assert.Single(history.OfType<NoteAdded>());
    }

    private sealed class TalkInMemory : ITalk
    {
        public Dictionary<Way, Reply> Replies { get; } = [];
        public List<Way> Asked { get; } = [];
        public List<(Guid, Way, string, string, string?)> Wrote { get; } = [];
        public Way? Down { get; set; }
        public Delivery Ends { get; set; } = Delivery.Taken;
        public Func<Task>? Meanwhile { get; init; }

        public Task<Talk> Read(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel) => throw new NotSupportedException();
        public Task<Reply?> EmailToAnswer(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel) => LastReply(with, Way.Email, since, ours, cancel);

        public Task<Reply?> LastReply(SendTo with, Way way, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel)
        {
            Asked.Add(way);
            return way == Down ? throw new HttpRequestException() : Task.FromResult(Replies.GetValueOrDefault(way));
        }

        public async Task<Delivery> Write(Guid id, Way way, string to, string text, Reply? answers, CancellationToken cancel)
        {
            Wrote.Add((id, way, to, text, answers?.Id));
            if (Meanwhile is not null) await Meanwhile();
            return Ends;
        }
    }

    [Theory]
    [InlineData(Delivery.Taken, 0, "The email to pat@example.com didn't go.")]
    [InlineData(Delivery.Refused, 1, "The email to pat@example.com didn't go. The text to (912) 555-0142 didn't go. Call the customer and record their answers here.")]
    [InlineData(Delivery.Unsure, 1, "The email to pat@example.com didn't go. The text to (912) 555-0142 may not have gone. Call the customer and record their answers here.")]
    public async Task What_did_not_go_is_noted_once_and_the_office_is_told_if_nothing_did(Delivery text, int told, string noted)
    {
        var id = await new SubmitFollowUp(_followUps, _catalogs).Run(new(new("7", "SAMPLE, PAT"), null, null, false, [new(Calcium.Id, "", [])]), Office);
        await _starts.Run();
        (_messages.Refuse, _messages.Text) = (true, text);
        await new SendToCustomer(_followUps, _messages).Run(new(id, (await _followUps.Get(id, default)).Version), new("pat@example.com", "912-555-0142"), Office);
        await _starts.Run();
        await _starts.Run();
        Assert.Equal(told, _messages.Told);
        Assert.Equal(noted, Assert.Single((await _followUps.Get(id, default)).History.OfType<NoteAdded>()).Text);
    }

    [Fact]
    public async Task What_the_office_handles_is_read_back_and_can_be_finished()
    {
        var followUp = await Submit(Calcium, Light);
        await _review.HandleInternally(Now(followUp), [followUp.Issues[0].Id], Office);
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal((IssueStatus.InProgress, true, ActionStatus.InProgress), (followUp.Issues[0].Status, followUp.Issues[0].Internal, followUp.Issues[0].Action!.Status));
        await _review.Skip(Now(followUp), [followUp.Issues[1].Id], Office);
        followUp = await _followUps.Get(followUp.Id, default);
        await _review.MarkDone(Now(followUp), followUp.Issues[0].Id, Office);
        Assert.Equal([Resolution.Fixed, Resolution.Skipped], (await _followUps.Get(followUp.Id, default)).Issues.Select(i => i.Resolution));
    }

    [Fact]
    public async Task A_started_visit_is_scheduled_once_and_its_task_kept_on_the_action()
    {
        var visit = new CatalogAction(Guid.NewGuid(), "Quality control visit", Tool.CreateQualityControl);
        await Edit(new SaveAction(visit), new SetMatches(Calcium.Id, [visit.Id]));
        await _starts.Run();
        var followUp = await Submit(Calcium);
        var (start, action) = (Start, followUp.Actions[0].Id);
        await Assert.ThrowsAsync<RuleBroken>(() => start.QualityControl(Now(followUp), action, new(2026, 12, 30), "nobody", "Look at the cell", Office));
        await start.QualityControl(Now(followUp), action, new(2026, 12, 30), "9", "Look at the cell", Office);
        _visits.Down = true;
        await Assert.ThrowsAsync<AggregateException>(() => _starts.Run());
        _visits.Down = false;
        await _starts.Run();
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal([followUp.Issues[0].History.OfType<ActionStarted>().Single().Id], _visits.Asked);
        var task = new LinkedRecord("ION", "task", "77");
        Assert.Equal((task, true), (followUp.Actions[0].Link, followUp.Issues[0].Visited));
        await _review.Reopen(Now(followUp), followUp.Issues[0].Id, Office);
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal((IssueStatus.ToReview, null), (followUp.Status, followUp.Actions[0].Link));
        Assert.Equal((new QualityControlInput(new(2026, 12, 30), VisitsInMemory.Alex, "Look at the cell"), task), followUp.StartOf(action));   // its log can still be read
    }

    private StartAction Start => new(_followUps, _visits, _visits, new(_followUps, _visits, new FixedClock()));

    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => Office.At; }

    [Fact]
    public async Task A_new_note_replaces_the_one_the_office_saw_and_finishes_the_action()
    {
        var change = new CatalogAction(Guid.NewGuid(), "Change the note", Tool.UpdateTaskNotes);
        await Edit(new SaveAction(change), new SetMatches(Calcium.Id, [change.Id]));
        await _starts.Run();
        var followUp = await Submit(Calcium);
        var action = followUp.Actions[0].Id;
        await Assert.ThrowsAsync<RuleBroken>(() => Start.TaskNote(Now(followUp), action, "60", "Older", "New", Office));
        await Assert.ThrowsAsync<RuleBroken>(() => Start.TaskNote(Now(followUp), action, "61", "Old\nnote", "New", Office));
        _visits.Refuse = "ION said no";
        await Start.TaskNote(Now(followUp), action, "60", "Old\nnote", "New", Office);
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal("ION said no", followUp.WhyNotMade(followUp.Actions[0]));
        _visits.Refuse = null;
        await Start.TaskNote(Now(followUp), action, "60", "Old\nnote", "New", Office);
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal(("New", Resolution.Fixed), (_visits.Has.Note, followUp.Issues[0].Resolution));
        Assert.Equal(new TaskNoteInput(_visits.Has.Link, "Old\nnote", "New"), followUp.StartOf(action)!.Value.Input);
    }

    [Fact]
    public async Task A_visit_that_is_not_logged_is_moved_and_read_back()
    {
        var move = new CatalogAction(Guid.NewGuid(), "Reschedule", Tool.RescheduleVisit);
        await Edit(new SaveAction(move), new SetMatches(Calcium.Id, [move.Id]));
        await _starts.Run();
        var followUp = await Submit(Calcium);
        var action = followUp.Actions[0].Id;
        await Assert.ThrowsAsync<RuleBroken>(() => Start.Reschedule(Now(followUp), action, "8", new(2027, 1, 4), "9", Office));
        await Start.Reschedule(Now(followUp), action, "9", new(2027, 1, 4), "9", Office);
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal((new RescheduleInput(Dec28, new(2027, 1, 4), VisitsInMemory.Alex), Dec28.Link), followUp.StartOf(action));
        Assert.Equal((true, new DateOnly(2027, 1, 4)), (followUp.Issues[0].Visited, followUp.Visit!.Date));
    }

    [Fact]
    public async Task Actions_from_before_there_were_tools_get_the_one_they_had()
    {
        var visit = new CatalogAction(Guid.NewGuid(), "Quality control visit", Tool.CreateQualityControl);
        await Edit(new SaveAction(visit), new SetMatches(Calcium.Id, [visit.Id, Clean.Id]));
        await _starts.Run();
        var followUp = await Submit(Calcium, Light);
        await using var db = new FollowUpsDb(FollowUpsDb.Options(Connection));
        await db.Database.MigrateAsync("20261230181736_Conversations");
        Assert.Equal(1, await db.Database.SqlQueryRaw<int>("select count(*)::int as \"Value\" from followups.catalog_action where not needs_estimate").SingleAsync());
        Assert.Equal(1, await db.Database.SqlQueryRaw<int>("select count(*)::int as \"Value\" from followups.action where not (chosen->>'needsEstimate')::boolean and not chosen ? 'tool'").SingleAsync());
        await db.Database.MigrateAsync();

        var after = await _followUps.Get(followUp.Id, default);
        Assert.Equal([visit, Clean], after.Actions.Select(a => a.Chosen), (a, b) => a!.Id == b!.Id && a.Tool == b.Tool);
        Assert.Equal(followUp.Issues[0].Matched.Select(m => (m.Id, m.Tool)), after.Issues[0].Matched.Select(m => (m.Id, m.Tool)));
        Assert.Equal(Tool.CreateQualityControl, (await _catalogs.Get(default)).Actions.Actions.Single(a => a.Id == visit.Id).Tool);
        Assert.False(after.RefreshProposedActions(new((await _catalogs.Get(default)).Actions), Office));   // nothing looks different
    }

    [Fact]
    public async Task The_first_load_gets_the_photos_it_came_in_without()
    {
        var id = new Guid("01a29ea1-b2bc-7021-a306-6292a08c7364");
        await _followUps.Save([FollowUp.Submit(new("1", "Pat"), null, "Alex", false,
            [new(Calcium, "Salt cell needs to be cleaned.", []), new(Light, "Inspect cell light on.", []), new(Cracked, "Pump basket needs to be replaced.", [])], Office, id)], default);
        await using var db = new FollowUpsDb(FollowUpsDb.Options(Connection));
        await db.Database.MigrateAsync("20261230212346_DetailsTemplates");
        await db.Database.MigrateAsync();
        Assert.Equal([1, 1, 2], (await _followUps.Get(id, default)).Issues.Select(i => i.Photos.Count));
        Assert.EndsWith(".jpg", (await _followUps.Get(id, default)).Issues[0].Photos[0].Key);
        await db.Database.MigrateAsync("20261230212346_DetailsTemplates");
        Assert.Equal([0, 0, 0], (await _followUps.Get(id, default)).Issues.Select(i => i.Photos.Count));
        await db.Database.MigrateAsync();
    }

    [Fact]
    public async Task What_the_check_finds_waits_for_the_office_and_every_answer_is_kept()
    {
        var followUp = await Submit(Calcium);
        _orders.Down = true;
        await Assert.ThrowsAsync<AggregateException>(() => _starts.Check(null));
        (_orders.Down, _orders.Has) = (false, [Order("5", WorkStage.Estimate), Order("6", WorkStage.Scheduled)]);
        await _starts.Check(Guid.NewGuid());   // someone else's page
        Assert.Empty(followUp.PossibleMatches(followUp.Actions[0]));
        await _starts.Check(followUp.Id);

        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal(["5", "6"], followUp.PossibleMatches(followUp.Actions[0]).Select(l => l.Id));
        var link = new LinkWorkOrder(_followUps, _orders);
        await link.NoneMatch(Now(followUp), followUp.Actions[0].Id, Office);
        followUp = await _followUps.Get(followUp.Id, default);
        await link.Run(Now(followUp), followUp.Actions[0].Id, "5", Office);
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal(("5", IssueStatus.ToReview), (followUp.Actions[0].Link!.Id, followUp.Status));
        await link.Unlink(Now(followUp), followUp.Actions[0].Id, Office);
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Empty(followUp.PossibleMatches(followUp.Actions[0]));
        Assert.Equal(["FollowUpSubmitted", "ActionProposed", "WorkOrdersFound", "MatchesDismissed", "RecordLinked", "RecordUnlinked"],
            followUp.Timeline.OrderBy(e => e.Id).Select(e => e.GetType().Name));
        await Assert.ThrowsAsync<RuleBroken>(() => link.Run(Now(followUp), followUp.Actions[0].Id, "404", Office));
        Assert.Empty(_orders.Made);
    }

    [Fact]
    public async Task An_estimate_ION_already_sent_is_kept_as_sent_and_stays_off_our_page()
    {
        var followUp = await Submit(Calcium);
        _orders.Has = [Order("5", WorkStage.Estimate) with { Sent = new(2026, 12, 8) }];
        await new LinkWorkOrder(_followUps, _orders).Run(Now(followUp), followUp.Actions[0].Id, "5", Office);
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal((IssueStatus.WaitingOnCustomer, new DateOnly(2026, 12, 8)), (followUp.Status, followUp.SentThere(followUp.Actions[0])));
        var catalog = (await _catalogs.Get(default)).Issues;
        Assert.Empty(Notice.ToAnswer(followUp, catalog).Items);
        Assert.Empty(Notice.Sent(followUp, catalog).Items);
    }

    [Fact]
    public async Task An_estimate_ION_sends_after_it_was_linked_is_noticed_once()
    {
        var followUp = await Submit(Calcium);
        _orders.Has = [Order("5", WorkStage.Estimate)];
        await new LinkWorkOrder(_followUps, _orders).Run(Now(followUp), followUp.Actions[0].Id, "5", Office);
        var check = new CheckSentEstimates(_followUps, _orders, TimeProvider.System);
        await check.Run();
        Assert.Equal(IssueStatus.ToReview, (await _followUps.Get(followUp.Id, default)).Status);
        _orders.Has = [Order("5", WorkStage.Estimate) with { Sent = new(2026, 12, 29) }];
        await check.Run();
        await check.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal((IssueStatus.WaitingOnCustomer, new DateOnly(2026, 12, 29)), (followUp.Status, followUp.SentThere(followUp.Actions[0])));
        Assert.Single(followUp.Timeline.OfType<LinkedEstimateSent>());
    }

    [Fact]
    public async Task An_approved_estimate_nobody_linked_becomes_one_new_work_order()
    {
        var followUp = await Submit(Calcium);
        followUp.RecordOutcome(followUp.Actions[0], Yes);
        await _followUps.Save([followUp], default);
        _orders.Down = true;
        await Assert.ThrowsAsync<AggregateException>(() => _starts.Run());
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.True(followUp.BeingMade(followUp.Actions[0]));
        _orders.Down = false;
        await _starts.Run();
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal(("100", IssueStatus.InProgress, false), (followUp.Actions[0].Link!.Id, followUp.Status, followUp.BeingMade(followUp.Actions[0])));
        var (key, order) = Assert.Single(_orders.Made);
        Assert.Equal((followUp.Timeline.OfType<EstimateApproved>().Single().Id, WorkStage.Scheduled, "Clean: Calcium build-up", 50m), (key, order.Stage, order.About, order.Estimate.Total));
    }

    [Fact]
    public async Task An_estimate_the_office_added_is_the_one_approved_and_no_second_one_is_made()
    {
        var followUp = await Submit(Calcium);
        await new LinkWorkOrder(_followUps, _orders).AskToAdd(Now(followUp), followUp.Actions[0].Id, Office);
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal(("100", IssueStatus.ToReview), (followUp.Actions[0].Link!.Id, followUp.Status));
        followUp.RecordOutcome(followUp.Actions[0], Yes);
        await _followUps.Save([followUp], default);
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal(WorkStage.Estimate, Assert.Single(_orders.Made).Order.Stage);
        Assert.Equal((followUp.Timeline.OfType<EstimateApproved>().Single().Id, "100"), Assert.Single(_orders.Accepted));
        var note = Assert.Single(followUp.Timeline.OfType<NoteAdded>()).Text;
        Assert.Contains("ION estimate 100 is now a general work order", note);
        Assert.DoesNotContain("Check its lines", note);
    }

    [Theory]
    [InlineData(null, "it comes to $1,065.00 there, and the customer approved $50.00")]
    [InlineData("work order 5 already has invoice 9.", "estimate 5 still needs changing to a general work order by hand: work order 5 already has invoice 9.")]
    public async Task An_approved_linked_estimate_is_tried_until_ION_answers_and_the_note_says_what_is_left(string? refuse, string left)
    {
        var followUp = await Submit(Calcium);
        _orders.Has = [Order("5", WorkStage.Estimate)];
        await new LinkWorkOrder(_followUps, _orders).Run(Now(followUp), followUp.Actions[0].Id, "5", Office);
        followUp = await _followUps.Get(followUp.Id, default);
        followUp.RecordOutcome(followUp.Actions[0], Yes);
        await _followUps.Save([followUp], default);
        (_orders.Down, _orders.Refuse, _orders.Total) = (true, refuse, 1065);
        await Assert.ThrowsAsync<AggregateException>(() => _starts.Run());
        Assert.Empty((await _followUps.Get(followUp.Id, default)).Timeline.OfType<NoteAdded>());
        _orders.Down = false;
        await _starts.Run();
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Contains(left, Assert.Single(followUp.Timeline.OfType<NoteAdded>()).Text);
        Assert.Equal(("5", IssueStatus.InProgress), (followUp.Actions[0].Link!.Id, followUp.Status));
        Assert.Empty(_orders.Made);
    }

    [Fact]
    public async Task A_refused_work_order_says_why_and_can_be_linked_by_hand()
    {
        var followUp = await Submit(Calcium);
        followUp.RecordOutcome(followUp.Actions[0], Yes);
        await _followUps.Save([followUp], default);
        _orders.Refuse = "No such item";
        await _starts.Run();
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal(("No such item", null), (followUp.WhyNotMade(followUp.Actions[0]), followUp.Actions[0].Link));
        _orders.Has = [Order("6", WorkStage.Scheduled)];
        await new LinkWorkOrder(_followUps, _orders).Run(Now(followUp), followUp.Actions[0].Id, "6", Office);
        followUp = await _followUps.Get(followUp.Id, default);
        Assert.Equal(("6", null, IssueStatus.InProgress), (followUp.Actions[0].Link!.Id, followUp.WhyNotMade(followUp.Actions[0]), followUp.Status));
    }

    private static readonly Outcome Yes = new(Answer.Approved, "office", Office.At, Channel.Phone, "Clean, $50");
    private static ListedWorkOrder Order(string id, WorkStage stage) => new(new("ION", "work order", id), new(2026, 12, 20), stage, "Estimate", "Cell", [], 50);

    private sealed class OrdersInMemory : IWorkOrders
    {
        public IReadOnlyList<ListedWorkOrder> Has { get; set; } = [];
        public List<(Guid Key, NewWorkOrder Order)> Made { get; } = [];
        public bool Down { get; set; }
        public string? Refuse { get; set; }

        public Task<IReadOnlyList<ListedWorkOrder>> Find(Customer customer, DateOnly since, CancellationToken cancel) =>
            Down ? throw new CantLookUp("Work orders") : Task.FromResult(Has);

        public List<(Guid Key, string Id)> Accepted { get; } = [];
        public decimal Total { get; set; } = 50;

        public Task<Accepted> Accept(Guid key, LinkedRecord estimate, CancellationToken cancel)
        {
            if (Down) throw new HttpRequestException();
            if (Refuse is not null) return Task.FromResult(new Accepted(null, Refuse));
            Accepted.Add((key, estimate.Id));
            return Task.FromResult(new Accepted(Total, null));
        }

        public Task<Made> Make(Guid key, NewWorkOrder order, CancellationToken cancel)
        {
            if (Down) throw new HttpRequestException();
            if (Refuse is not null) return Task.FromResult(new Made(null, Refuse));
            Made.Add((key, order));
            return Task.FromResult(new Made(new("ION", "work order", "100"), null));
        }
    }

    private sealed class VisitsInMemory : IVisits, ITasks
    {
        public static readonly Person Alex = new(new("ION", "user", "9"), "Alex");
        public List<Guid> Asked { get; } = [];
        public bool Down { get; set; }

        public Task<IReadOnlyList<Person>> Technicians(CancellationToken cancel) => Task.FromResult<IReadOnlyList<Person>>([Alex]);
        public Task<Made> Schedule(Guid key, Customer customer, QualityControlInput visit, CancellationToken cancel)
        {
            if (Down) throw new HttpRequestException();
            Asked.Add(key);
            return Task.FromResult(new Made(new("ION", "task", "77"), null));
        }

        public ListedTask Has { get; set; } = new(new("ION", "task", "60"), "Pool maintenance", "Monthly", "Sam", "Old\nnote");
        public string? Refuse { get; set; }

        Task<IReadOnlyList<ListedTask>> ITasks.Find(Customer customer, CancellationToken cancel) => Task.FromResult<IReadOnlyList<ListedTask>>([Has]);
        public Task<Made> ReplaceNote(Guid key, Customer customer, TaskNoteInput change, CancellationToken cancel)
        {
            if (Refuse is not null) return Task.FromResult(new Made(null, Refuse));
            Has = Has with { Note = change.Note };
            return Task.FromResult(new Made(change.Task, null));
        }

        public Task<Made> Move(Guid key, Customer customer, RescheduleInput change, CancellationToken cancel) => Task.FromResult(new Made(change.Visit.Link, null));
        public Task<IReadOnlyList<FoundVisit>> Find(Customer customer, DateOnly from, DateOnly to, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<FoundVisit>>([new(Dec28, "Pool maintenance"), new(Dec28 with { Link = Dec28.Link with { Id = "8" } }, "Logged", Logged: true)]);
        public Task<IReadOnlyList<VisitLog>> LogsOf(Customer customer, Visit visit, CancellationToken cancel) => throw new NotSupportedException();
        public Task<IReadOnlyList<VisitLog>> LogsOf(Customer customer, LinkedRecord task, DateOnly day, CancellationToken cancel) => throw new NotSupportedException();
    }

    private sealed class MessagesInMemory : IMessages
    {
        public List<(Guid Key, string To, Notice Notice, string Link)> Sent { get; } = [];
        public int Told { get; private set; }
        public bool Down { get; set; }
        public bool Refuse { get; set; }

        public List<(Guid Key, string Phone, string Link)> Texts { get; } = [];
        public Delivery Text { get; set; } = Delivery.Taken;

        public string? WhyNot(SendTo to) => null;

        public async Task<Delivery> EmailNotice(Guid key, string to, Notice notice, string linkKey, CancellationToken cancel)
        {
            if (Down) throw new HttpRequestException();
            if (!Refuse) Sent.Add((key, to, notice, linkKey));
            return Refuse ? Delivery.Refused : Delivery.Taken;
        }

        /// <summary>The same key never makes a second text, as in commsservice.</summary>
        public async Task<Delivery> TextNotice(Guid key, string phone, Notice notice, string linkKey, CancellationToken cancel)
        {
            if (!Texts.Contains((key, phone, linkKey))) Texts.Add((key, phone, linkKey));
            return Text;
        }

        public Task TellOfficeNotSent(Guid key, Customer customer, SendTo to, CancellationToken cancel) { Told++; return Task.CompletedTask; }
    }
}
