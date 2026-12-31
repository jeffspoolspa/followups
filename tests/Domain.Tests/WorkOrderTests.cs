using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;
using static Domain.Tests.Make;
using Action = Domain.FollowUps.Action;

namespace Domain.Tests;

/// <summary>An action and the estimate or work order it has in the other system.</summary>
public class WorkOrderTests
{
    private readonly Make _make = new();

    private static ListedWorkOrder Found(string id, WorkStage stage = WorkStage.Estimate, int daysAgo = 5, params Line[] lines) =>
        new(new("ION", "work order", id), new DateOnly(2026, 12, 29).AddDays(-daysAgo), stage, "", "", lines, 0);

    private static string[] Ids(FollowUp followUp, int action = 0) => [.. followUp.PossibleMatches(followUp.Actions[action]).Select(l => l.Id)];
    private static string[] Raised(FollowUp followUp) => [.. followUp.TakeRaised().Select(e => e.GetType().Name)];

    [Fact]
    public void Old_estimates_are_brought_up_but_old_work_is_not_and_a_shared_part_comes_first()
    {
        var followUp = _make.FollowUp(Calcium);
        followUp.MatchesFound(followUp.Actions[0], [Found("new"), Found("old", daysAgo: 200), Found("part", daysAgo: 100, lines: new Line("Clean", 1, 50, false, Listed)),
            Found("done", WorkStage.Done, 30), Found("long done", WorkStage.Done, 31)], Office);
        Assert.Equal(["part", "new", "done", "old"], Ids(followUp));
        Assert.Equal(IssueStatus.ToReview, followUp.Status);
        Assert.Null(followUp.Actions[0].Link);
    }

    [Fact]
    public void Nothing_is_sent_or_approved_until_the_matches_are_answered_and_only_new_ones_come_back()
    {
        var followUp = _make.FollowUp(Calcium);
        followUp.MatchesFound(followUp.Actions[0], [Found("1")], Office);
        Assert.Throws<RuleBroken>(() => followUp.Send(new("pat@example.com"), "key", Office));
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(followUp.Actions[0], Says(Answer.Approved, Channel.Phone)));
        Assert.Throws<RuleBroken>(() => followUp.AskWorkOrder(followUp.Actions[0], Office));
        followUp.DismissMatches(followUp.Actions[0], Office);
        followUp.TakeRaised();

        followUp.MatchesFound(followUp.Actions[0], [Found("1")], Office);
        Assert.Empty(Raised(followUp));
        followUp.MatchesFound(followUp.Actions[0], [Found("1"), Found("2")], Office);
        Assert.Equal(["2"], Ids(followUp));
        followUp.MatchesFound(followUp.Actions[0], [Found("1")], Office);   // gone from the other system
        Assert.Empty(Ids(followUp));
        followUp.Send(new("pat@example.com"), "key", Office);
    }

    [Fact]
    public void A_blank_estimate_is_not_checked_and_takes_the_lines_of_the_one_linked()
    {
        var followUp = _make.FollowUp(Basket);
        followUp.MatchesFound(followUp.Actions[0], [Found("1")], Office);
        Assert.Empty(Raised(followUp));
        Line basket = new("Basket", 2, 25, true, Listed);
        followUp.LinkWorkOrder(followUp.Actions[0], Found("1", lines: basket), Office);
        Assert.Equal(["RecordLinked", "EstimateEdited"], Raised(followUp));
        Assert.Equal([basket], followUp.Actions[0].Estimate!.Lines);
        Assert.Equal(IssueStatus.ToReview, followUp.Status);
        followUp.Send(new("pat@example.com"), "key", Office);
        Assert.Throws<RuleBroken>(() => followUp.UnlinkRecord(followUp.Actions[0], Office));
    }

    [Theory]
    [InlineData(WorkStage.Scheduled, IssueStatus.InProgress, null)]
    [InlineData(WorkStage.Done, IssueStatus.Resolved, Resolution.Fixed)]
    public void Work_already_on_its_way_needs_no_answer_and_a_wrong_link_is_undone(WorkStage stage, IssueStatus status, Resolution? resolution)
    {
        var followUp = _make.FollowUp(Calcium, Light);
        followUp.LinkWorkOrder(followUp.Actions[0], Found("1", stage), Office);
        Assert.All(followUp.Issues, i => Assert.Equal((status, resolution), (i.Status, i.Resolution)));
        followUp.UnlinkRecord(followUp.Actions[0], Office);
        Assert.All(followUp.Issues, i => Assert.Equal((IssueStatus.ToReview, (Resolution?)null), (i.Status, i.Resolution)));
        Assert.Equal((null, ActionStatus.Proposed), (followUp.Actions[0].Link, followUp.Actions[0].Status));
        followUp.Send(new("pat@example.com"), "key", Office);
    }

    [Fact]
    public void An_estimate_the_customer_was_already_sent_there_waits_for_their_answer_and_is_the_one_they_answer()
    {
        var followUp = _make.FollowUp(Calcium, Light, Basket);
        var action = followUp.Actions[0];
        var sent = Found("1", lines: new Line("Card fee", 1, 60, false)) with { Sent = new(2026, 12, 8) };
        followUp.LinkWorkOrder(action, sent, Office);
        Assert.Equal(["RecordLinked", "EstimateEdited", "LinkedEstimateSent"], Raised(followUp));
        followUp.NoticeSent(action, sent, Office);
        Assert.Empty(Raised(followUp));
        Assert.Equal([IssueStatus.WaitingOnCustomer, IssueStatus.WaitingOnCustomer, IssueStatus.ToReview], followUp.Issues.Select(i => i.Status));
        Assert.Equal((60m, new DateOnly(2026, 12, 8), false, null), (action.Estimate!.Total, followUp.SentThere(action), followUp.Sent, followUp.LinkKey));

        followUp.UnlinkRecord(action, Office);   // the wrong one
        Assert.Equal((IssueStatus.ToReview, null), (followUp.Issues[0].Status, followUp.SentThere(action)));
        followUp.LinkWorkOrder(action, sent, Office);
        followUp.RecordOutcome(action, Says(Answer.Denied, Channel.Phone));   // its line isn't on the list, which only matters for a new work order
        Assert.False(followUp.CanUnlink(action));
        followUp.ReopenIssue(followUp.Issues[0], Office);
        Assert.Equal(IssueStatus.WaitingOnCustomer, followUp.Issues[1].Status);
        followUp.RecordOutcome(action, Says(Answer.Approved, Channel.Phone));
        Assert.Equal((IssueStatus.InProgress, "1"), (followUp.Issues[0].Status, action.Link!.Id));
    }

    [Fact]
    public void One_marked_sent_before_that_had_its_own_event_gets_it()
    {
        Line clean = new("Clean", 1, 50, false, Listed);
        var found = Found("1", lines: clean) with { Sent = new(2026, 12, 8) };
        var action = Action.Restore(Guid.NewGuid(), Clean, ActionStatus.Proposed, Estimate.Restore(Guid.NewGuid(), [clean], true, null), found.Link);
        var issue = Issue.Restore(Guid.NewGuid(), new(Calcium, "", []), IssueStatus.WaitingOnCustomer, [Clean], action, null);
        var followUp = FollowUp.Restore(Guid.NewGuid(), 1, new("1", "Pat"), null, null, false, null, null, [issue], [new RecordLinked([issue], action, found.Link, Office)]);
        followUp.NoticeSent(action, found, Office);
        Assert.Equal((new DateOnly(2026, 12, 8), IssueStatus.WaitingOnCustomer, true), (followUp.SentThere(action), issue.Status, followUp.CanUnlink(action)));
        Assert.Empty(followUp.LinkedToReview);
    }

    [Fact]
    public void A_linked_estimate_replaces_ours_and_needs_no_picking()
    {
        var followUp = _make.FollowUp(Calcium);
        var action = followUp.Actions[0];
        followUp.LinkWorkOrder(action, Found("1", lines: new Line("Not priced", 1, 0, false)), Office);
        Assert.Equal(CleanLines.Lines, action.Estimate!.Lines);
        Line theirs = new("Not on the list", 1, 60, false);
        followUp.LinkWorkOrder(action, Found("2", lines: theirs), Office);
        Assert.Equal([theirs], action.Estimate.Lines);
        Assert.Equal((IssueStatus.ToReview, false), (followUp.Status, FollowUp.NeedsPicking(action)));
        followUp.UnlinkRecord(action, Office);
        Assert.True(FollowUp.NeedsPicking(action));
        followUp.LinkWorkOrder(action, Found("2", lines: theirs), Office);
        followUp.Send(new("pat@example.com"), "key", Office);
    }

    [Fact]
    public void One_linked_to_an_action_is_not_brought_up_for_another()
    {
        var followUp = _make.FollowUp(Calcium, Dead);
        foreach (var action in followUp.Actions) followUp.MatchesFound(action, [Found("1")], Office);
        followUp.LinkWorkOrder(followUp.Actions[0], Found("1"), Office);
        Assert.Empty(Ids(followUp, 1));
        Assert.Throws<RuleBroken>(() => followUp.LinkWorkOrder(followUp.Actions[1], Found("1"), Office));
    }

    [Fact]
    public void A_catalog_change_keeps_what_an_action_is_linked_to()
    {
        var followUp = _make.FollowUp(Calcium);
        followUp.LinkWorkOrder(followUp.Actions[0], Found("1"), Office);
        _make.Book.Edit(new SaveAction(Clean with { Name = "Cell clean" }), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Equal(("Cell clean", "1"), (followUp.Actions[0].Chosen.Name, followUp.Actions[0].Link?.Id));
    }

    [Fact]
    public void While_ours_is_being_added_nothing_else_moves_it()
    {
        var followUp = _make.FollowUp(Calcium);
        followUp.AskWorkOrder(followUp.Actions[0], Office);
        var asked = Assert.Single(followUp.TakeRaised()).Id;
        Assert.True(followUp.BeingMade(followUp.Actions[0]));
        Assert.Throws<RuleBroken>(() => followUp.AskWorkOrder(followUp.Actions[0], Office));
        Assert.Throws<RuleBroken>(() => followUp.Send(new("pat@example.com"), "key", Office));
        Assert.Throws<RuleBroken>(() => followUp.EditEstimate(followUp.Actions[0], [new("Clean", 1, 60, false, Listed)], Office));
        Assert.Throws<RuleBroken>(() => followUp.SkipIssues([followUp.Issues[0]], Office));

        followUp.RecordIsRefused(asked, "No such item", Office);
        Assert.Equal(("No such item", false), (followUp.WhyNotMade(followUp.Actions[0]), followUp.BeingMade(followUp.Actions[0])));
        followUp.RecordIs(asked, new("ION", "work order", "9"), Office);   // too late: it was refused
        Assert.Null(followUp.Actions[0].Link);

        followUp.AskWorkOrder(followUp.Actions[0], Office);
        followUp.RecordIs(followUp.TakeRaised().OfType<WorkOrderAsked>().Single().Id, new("ION", "work order", "9"), Office);
        Assert.Equal(("9", null), (followUp.Actions[0].Link!.Id, followUp.WhyNotMade(followUp.Actions[0])));
        followUp.Send(new("pat@example.com"), "key", Office);
    }

    [Fact]
    public void A_refused_work_order_of_an_approved_estimate_can_be_asked_for_again()
    {
        var followUp = _make.FollowUp(Calcium);
        var action = followUp.Actions[0];
        followUp.RecordOutcome(action, Says(Answer.Approved, Channel.Phone));
        Assert.Throws<RuleBroken>(() => followUp.AskWorkOrder(action, Office));   // the first is still being made
        followUp.RecordIsRefused(followUp.TakeRaised().OfType<EstimateApproved>().Single().Id, "No form", Office);

        followUp.AskWorkOrder(action, Office);
        Assert.Equal((IssueStatus.InProgress, true, null), (followUp.Status, followUp.BeingMade(action), followUp.WhyNotMade(action)));
        Assert.Throws<RuleBroken>(() => followUp.AskWorkOrder(action, Office));
        followUp.RecordIs(followUp.TakeRaised().OfType<WorkOrderAsked>().Single().Id, new("ION", "work order", "9"), Office);
        Assert.Equal((IssueStatus.InProgress, "9"), (followUp.Status, action.Link!.Id));
        Assert.Throws<RuleBroken>(() => followUp.AskWorkOrder(action, Office));
    }
}
