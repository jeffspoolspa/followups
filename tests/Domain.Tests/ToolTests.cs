using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;
using static Domain.Tests.Make;

namespace Domain.Tests;

public class ToolTests
{
    private static readonly LinkedRecord Task = new("ION", "task", "77");
    private static readonly TaskNoteInput NewNote = new(Task, "Old", " Try a filter clean ");
    private static readonly Visit Its = new(new("ION", "calendar entry", "55"), new(2026, 12, 28), "Sam");
    private static readonly RescheduleInput Later = new(Its, new(2027, 1, 4), Tomorrow.Technician);
    private readonly Make _make = new();

    private (FollowUp, Issue, Domain.FollowUps.Action) With(CatalogAction action)
    {
        _make.Book.Edit(new SetMatches(Unmatched.Id, [action.Id]), Office);
        var followUp = _make.FollowUp(Unmatched);
        return (followUp, followUp.Issues[0], followUp.Actions[0]);
    }

    [Fact]
    public void Only_an_action_that_creates_an_estimate_gets_one_or_has_a_template()
    {
        foreach (var other in new[] { Return, ChangeNote, Reschedule })
        {
            Assert.Null(With(other).Item3.Estimate);
            Assert.Throws<RuleBroken>(() => _make.Book.Edit(new SaveAction(other with { Template = CleanLines }), Office));
        }
        Assert.NotNull(With(Replace).Item3.Estimate);
    }

    [Fact]
    public void An_action_is_started_only_with_what_its_own_tool_needs()
    {
        (CatalogAction Action, ToolInput Input)[] own = [(Return, Tomorrow), (ChangeNote, NewNote), (Reschedule, Later)];
        foreach (var (action, _) in own)
            foreach (var (other, input) in own.Where(o => o.Action != action))
            {
                var (followUp, _, its) = With(action);
                Assert.Throws<RuleBroken>(() => followUp.StartAction(its, input, Office));
            }
    }

    [Fact]
    public void A_new_note_is_done_as_soon_as_it_is_there_and_the_history_keeps_both()
    {
        var (followUp, issue, action) = With(ChangeNote);
        Assert.Throws<RuleBroken>(() => followUp.StartAction(action, NewNote with { Note = "Old " }, Office));
        followUp.StartAction(action, NewNote, Office);
        Assert.True(followUp.BeingMade(action));
        var asked = issue.History[^1].Id;
        followUp.RecordIs(asked, Task, Office);
        followUp.RecordIs(asked, Task, Office);
        Assert.Equal((Resolution.Fixed, ActionStatus.Completed, Task), (issue.Resolution, action.Status, action.Link));
        Assert.Equal(new TaskNoteInput(Task, "Old", "Try a filter clean"), Assert.Single(issue.History.OfType<ActionStarted>()).Input);
        Assert.Equal(["ActionStarted", "RecordLinked", "ActionFinished", "IssueResolved", "FollowUpResolved"], followUp.TakeRaised().Select(e => e.GetType().Name));
    }

    [Fact]
    public void A_note_can_be_taken_off_and_a_refused_one_tried_again()
    {
        var (followUp, issue, action) = With(ChangeNote);
        followUp.StartAction(action, NewNote with { Note = "" }, Office);
        followUp.RecordIsRefused(issue.History[^1].Id, "Someone changed it", Office);
        Assert.Equal((IssueStatus.InProgress, "Someone changed it"), (issue.Status, followUp.WhyNotMade(action)));
        followUp.StartAction(action, NewNote, Office);
        Assert.True(followUp.BeingMade(action));
    }

    [Fact]
    public void A_moved_visit_stays_open_until_the_office_has_read_its_log()
    {
        var (followUp, issue, action) = With(Reschedule);
        followUp.LinkVisit(Its, Office);
        Assert.Throws<RuleBroken>(() => followUp.StartAction(action, Later with { Date = new(2026, 12, 28) }, Office));
        followUp.StartAction(action, Later, Office);
        followUp.RecordIs(issue.History[^1].Id, Its.Link, Office);
        Assert.Equal((IssueStatus.InProgress, true), (issue.Status, issue.Visited));
        Assert.Equal(new(Its.Link, Later.Date, "Alex"), followUp.Visit);   // its log is looked for on the new day
        followUp.MarkDone(issue, Office);
        Assert.Equal(Resolution.Fixed, issue.Resolution);
    }

    [Fact]
    public void Two_actions_can_change_the_same_task()
    {
        CatalogAction other = ChangeNote with { Id = Guid.NewGuid(), Name = "Other note" };
        _make.Book.Edit(new SaveAction(other), Office);
        _make.Book.Edit(new SetMatches(Unmatched.Id, [ChangeNote.Id]), Office);
        _make.Book.Edit(new SetMatches(Basket.Id, [other.Id]), Office);
        var followUp = _make.FollowUp(Unmatched, Basket);
        foreach (var issue in followUp.Issues)
        {
            followUp.StartAction(issue.Action!, NewNote, Office);
            followUp.RecordIs(issue.History[^1].Id, Task, Office);
        }
        Assert.Equal(IssueStatus.Resolved, followUp.Status);
    }

    [Fact]
    public void Its_own_visit_comes_first_to_move_and_other_days_that_passed_are_left_out()
    {
        var (followUp, _, _) = With(Reschedule);
        DateOnly today = new(2026, 12, 30);
        Assert.Equal((today, new DateOnly(2027, 2, 28)), followUp.MoveWindow(today));
        followUp.LinkVisit(Its, Office);
        Assert.Equal(Its.Date, followUp.MoveWindow(today).From);
        Visit missed = new(Its.Link with { Id = "1" }, new(2026, 12, 29), "Sam"), next = new(Its.Link with { Id = "2" }, new(2026, 12, 31), "Sam"), after = new(Its.Link with { Id = "3" }, new(2027, 1, 7), "Sam");
        Assert.Equal([Its, next, after], followUp.ToMove([after, missed, next, Its], v => v, today));
    }
}
