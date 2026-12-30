using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;
using static Domain.Tests.Make;

namespace Domain.Tests;

/// <summary>From sent to resolved.</summary>
public class OutcomeTests
{
    private static readonly LinkedRecord Order = new("ION", "work order", "5264355");
    private readonly Make _make = new();

    private static string[] Raised(FollowUp followUp) => [.. followUp.TakeRaised().Select(e => e.GetType().Name)];

    [Fact]
    public void An_approved_estimate_starts_its_action_for_every_issue_it_covers()
    {
        var followUp = _make.Sent(Calcium, Light);
        followUp.RecordOutcome(followUp.Actions[0], Says(Answer.Approved));
        Assert.Equal(["EstimateApproved"], Raised(followUp));
        Assert.Equal(IssueStatus.InProgress, followUp.Status);
        var action = Assert.Single(followUp.Actions);
        Assert.Equal((ActionStatus.InProgress, Answer.Approved), (action.Status, action.Estimate!.Outcome!.Answer));
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(followUp.Actions[0], Says(Answer.Denied)));
    }

    [Fact]
    public void Denied_issues_are_resolved_and_the_follow_up_only_once_all_are()
    {
        var followUp = _make.Sent(Calcium, Dead);
        followUp.RecordOutcome(followUp.Actions[0], Says(Answer.Denied));
        Assert.Equal(["EstimateDenied", "IssueResolved"], Raised(followUp));
        Assert.Equal((Resolution.CustomerHandling, IssueStatus.WaitingOnCustomer), (followUp.Issues[0].Resolution, followUp.Status));
        followUp.RecordOutcome(followUp.Actions[1], Says(Answer.Denied));
        Assert.Equal(["EstimateDenied", "IssueResolved", "FollowUpResolved"], Raised(followUp));
    }

    [Fact]
    public void A_customer_answers_by_link_only_once_sent_but_by_phone_any_time()
    {
        var followUp = _make.FollowUp(Calcium);
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(followUp.Actions[0], Says(Answer.Approved)));
        followUp.RecordOutcome(followUp.Actions[0], Says(Answer.Approved, Channel.Phone));
        Assert.Equal(IssueStatus.InProgress, followUp.Status);
    }

    [Fact]
    public void Finishing_a_work_order_resolves_the_issues_of_its_action_and_no_others()
    {
        var followUp = _make.Sent(Calcium, Light, Dead);
        foreach (var proposed in followUp.Actions) followUp.RecordOutcome(proposed, Says(Answer.Approved));
        var diagnosis = Order with { Id = "5264356" };
        followUp.LinkRecord(followUp.Issues[0].Action!, Order, Office);
        followUp.LinkRecord(followUp.Issues[0].Action!, Order, Office);
        followUp.LinkRecord(followUp.Issues[2].Action!, diagnosis, Office);
        Assert.Equal(2, Raised(followUp).Count(e => e == nameof(RecordLinked)));

        followUp.FinishRecord(Order, cancelled: false, Office);
        Assert.Equal([Resolution.Fixed, Resolution.Fixed, null], followUp.Issues.Select(i => i.Resolution));
        Assert.Equal(["ActionFinished", "IssueResolved"], Raised(followUp));
        followUp.FinishRecord(Order, cancelled: false, Office);
        Assert.Empty(Raised(followUp));

        followUp.FinishRecord(diagnosis, cancelled: false, Office);
        Assert.Equal(["ActionFinished", "IssueResolved", "FollowUpResolved"], Raised(followUp));
        Assert.All(followUp.Actions, a => Assert.Equal(ActionStatus.Completed, a.Status));
    }

    [Fact]
    public void Each_action_has_its_own_record_and_only_once_it_goes_ahead()
    {
        var followUp = _make.Sent(Calcium, Dead);
        Assert.Throws<RuleBroken>(() => followUp.LinkRecord(followUp.Actions[0], Order, Office));
        foreach (var action in followUp.Actions) followUp.RecordOutcome(action, Says(Answer.Approved));
        followUp.LinkRecord(followUp.Actions[0], Order, Office);
        Assert.Throws<RuleBroken>(() => followUp.LinkRecord(followUp.Actions[1], Order, Office));
        Assert.Throws<RuleBroken>(() => followUp.LinkRecord(followUp.Actions[0], Order with { Id = "1" }, Office));
        Assert.Equal((Order, null), (followUp.Actions[0].Link, followUp.Actions[1].Link));
    }

    [Fact]
    public void A_cancelled_job_goes_back_to_review_with_the_same_action_unanswered()
    {
        var followUp = _make.Sent(Calcium, Light);
        var first = followUp.Actions[0];
        followUp.RecordOutcome(first, Says(Answer.Approved));
        followUp.LinkRecord(followUp.Issues[0].Action!, Order, Office);
        followUp.FinishRecord(Order, cancelled: true, Office);

        var again = Assert.Single(followUp.Actions);
        Assert.NotSame(first, again);
        Assert.Equal((Clean, null, IssueStatus.ToReview), (again.Chosen, again.Estimate!.Outcome, followUp.Status));
        Assert.Equal((ActionStatus.Proposed, null), (again.Status, again.Link));
        Assert.Contains(followUp.Issues[0].History, e => e is EstimateApproved);
    }

    [Fact]
    public void Once_sent_a_catalog_change_never_reaches_it()
    {
        var followUp = _make.Sent(Calcium);
        var sent = followUp.Issues[0].Action;
        _make.Book.Edit(new SetMatches(Calcium.Id, [Replace.Id]), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Same(sent, followUp.Issues[0].Action);
        Assert.Equal(IssueStatus.WaitingOnCustomer, followUp.Status);
        Assert.Empty(Raised(followUp));
    }

    [Fact]
    public void A_declined_action_is_reopened_and_answered_again_without_sending_again()
    {
        var followUp = _make.Sent(Calcium, Light);
        var proposed = followUp.Actions[0];
        followUp.RecordOutcome(proposed, Says(Answer.Denied));
        followUp.TakeRaised();
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(proposed, Says(Answer.Approved, Channel.Phone)));

        followUp.ReopenIssue(followUp.Issues[0], Office);
        Assert.Equal(["IssueReopened"], Raised(followUp));
        Assert.All(followUp.Issues, i => Assert.Equal((IssueStatus.WaitingOnCustomer, null), (i.Status, i.Resolution)));
        Assert.Throws<RuleBroken>(() => followUp.ReopenIssue(followUp.Issues[0], Office));
        followUp.RecordOutcome(proposed, Says(Answer.Approved, Channel.Phone));
        Assert.Equal(["EstimateApproved"], Raised(followUp));
        Assert.All(followUp.Issues, i => Assert.Equal((IssueStatus.InProgress, null), (i.Status, i.Resolution)));
        Assert.Contains(followUp.Issues[0].History, e => e is EstimateDenied);
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(proposed, Says(Answer.Denied)));
    }

    [Fact]
    public void The_options_are_the_actions_that_fix_every_issue_sharing_it()
    {
        Assert.Equal([Clean, Replace], Options());
        _make.Book.Edit(new SetMatches(Light.Id, [Clean.Id]), Office);
        Assert.Equal([Clean], Options());

        IReadOnlyList<CatalogAction> Options()
        {
            var followUp = _make.FollowUp(Calcium, Light);
            return followUp.OptionsFor(followUp.Actions[0]);
        }
    }

    [Fact]
    public void The_timeline_shows_a_shared_event_once()
    {
        var followUp = _make.Sent(Calcium, Light);
        followUp.RecordOutcome(followUp.Actions[0], Says(Answer.Denied));
        Assert.Equal(["FollowUpSubmitted", "ActionProposed", "FollowUpSent", "EstimateDenied", "IssueResolved", "FollowUpResolved"],
            followUp.Timeline.Select(e => e.GetType().Name));
    }
}
