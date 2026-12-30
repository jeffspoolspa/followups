using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;
using static Domain.Tests.Make;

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
        Assert.Throws<RuleBroken>(() => followUp.Send("pat@example.com", "key", Office));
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
        followUp.Send("pat@example.com", "key", Office);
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
        followUp.Send("pat@example.com", "key", Office);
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
        followUp.Send("pat@example.com", "key", Office);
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
        Assert.Throws<RuleBroken>(() => followUp.Send("pat@example.com", "key", Office));
        Assert.Throws<RuleBroken>(() => followUp.EditEstimate(followUp.Actions[0], [new("Clean", 1, 60, false, Listed)], Office));
        Assert.Throws<RuleBroken>(() => followUp.SkipIssues([followUp.Issues[0]], Office));

        followUp.WorkOrderIsRefused(asked, "No such item", Office);
        Assert.Equal(("No such item", false), (followUp.WhyNotMade(followUp.Actions[0]), followUp.BeingMade(followUp.Actions[0])));
        followUp.WorkOrderIs(asked, new("ION", "work order", "9"), Office);   // too late: it was refused
        Assert.Null(followUp.Actions[0].Link);

        followUp.AskWorkOrder(followUp.Actions[0], Office);
        followUp.WorkOrderIs(followUp.TakeRaised().OfType<WorkOrderAsked>().Single().Id, new("ION", "work order", "9"), Office);
        Assert.Equal(("9", null), (followUp.Actions[0].Link!.Id, followUp.WhyNotMade(followUp.Actions[0])));
        followUp.Send("pat@example.com", "key", Office);
    }
}
