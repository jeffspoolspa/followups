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
    public void An_approval_makes_one_action_for_every_issue_it_covers()
    {
        var followUp = _make.Sent(Calcium, Light);
        followUp.RecordOutcome(followUp.ProposedActions[0], Says(Answer.Approved));
        Assert.Equal(["ActionApproved"], Raised(followUp));
        Assert.Equal(IssueStatus.InProgress, followUp.Status);
        Assert.Same(followUp.Issues[0].Action, followUp.Issues[1].Action);
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(followUp.ProposedActions[0], Says(Answer.Denied)));
    }

    [Fact]
    public void Denied_issues_are_resolved_and_the_follow_up_only_once_all_are()
    {
        var followUp = _make.Sent(Calcium, Dead);
        followUp.RecordOutcome(followUp.ProposedActions[0], Says(Answer.Denied));
        Assert.Equal(["ActionDenied", "IssueResolved"], Raised(followUp));
        Assert.Equal((Resolution.CustomerHandling, IssueStatus.WaitingOnCustomer), (followUp.Issues[0].Resolution, followUp.Status));
        followUp.RecordOutcome(followUp.ProposedActions[1], Says(Answer.Denied));
        Assert.Equal(["ActionDenied", "IssueResolved", "FollowUpResolved"], Raised(followUp));
    }

    [Fact]
    public void A_customer_answers_by_link_only_once_sent_but_by_phone_any_time()
    {
        var followUp = _make.FollowUp(Calcium);
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(followUp.ProposedActions[0], Says(Answer.Approved)));
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(followUp.ProposedActions[0], Says(Answer.Approved, Channel.Office)));
        followUp.RecordOutcome(followUp.ProposedActions[0], Says(Answer.Approved, Channel.Phone));
        Assert.Equal(IssueStatus.InProgress, followUp.Status);
    }

    [Fact]
    public void Finishing_a_shared_work_order_resolves_every_issue_on_it()
    {
        var followUp = _make.Sent(Calcium, Light, Dead);
        foreach (var proposed in followUp.ProposedActions) followUp.RecordOutcome(proposed, Says(Answer.Approved));
        foreach (var action in followUp.Issues.Select(i => i.Action!).Distinct()) followUp.LinkRecord(action, Order, Office);
        followUp.LinkRecord(followUp.Issues[0].Action!, Order, Office);
        Assert.Equal(2, Raised(followUp).Count(e => e == nameof(RecordLinked)));

        followUp.FinishRecord(Order, cancelled: false, Office);
        Assert.Equal([Resolution.Fixed, Resolution.Fixed, null], followUp.Issues.Select(i => i.Resolution));
        // The diagnosis is done, so its issue waits for the office to say what was found
        Assert.Equal((IssueStatus.ToReview, null, 0), (followUp.Issues[2].Status, followUp.Issues[2].Proposed, followUp.Issues[2].Links.Count));
        Assert.Equal(["ActionFinished", "IssueResolved", "ActionFinished"], Raised(followUp));
        followUp.FinishRecord(Order, cancelled: false, Office);
        Assert.Empty(Raised(followUp));

        followUp.CorrectIssue(followUp.Issues[2], Calcium, Office);
        followUp.ProposeActions(_make.Lookup, Office);
        followUp.Send("pat@example.com", Office);
        Assert.Equal(IssueStatus.WaitingOnCustomer, followUp.Status);
    }

    [Fact]
    public void A_cancelled_job_goes_back_to_review_with_the_same_action_unanswered()
    {
        var followUp = _make.Sent(Calcium, Light);
        var first = followUp.ProposedActions[0];
        followUp.RecordOutcome(first, Says(Answer.Approved));
        followUp.LinkRecord(followUp.Issues[0].Action!, Order, Office);
        followUp.FinishRecord(Order, cancelled: true, Office);

        var again = Assert.Single(followUp.ProposedActions);
        Assert.NotSame(first, again);
        Assert.Equal((Clean, null, IssueStatus.ToReview), (again.Chosen, again.Outcome, followUp.Status));
        Assert.Contains(followUp.Issues[0].History, e => e is ActionApproved);
    }

    [Fact]
    public void Once_sent_a_catalog_change_reaches_it_only_through_ChangeProposedAction()
    {
        var followUp = _make.Sent(Calcium, Light, Dead);
        _make.Book.Edit(new SetMatches(Calcium.Id, [Replace.Id]), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Equal(Clean, followUp.Issues[0].Proposed!.Chosen);

        followUp.ChangeProposedAction([followUp.Issues[0]], _make.Lookup, Office);
        // The issue that shared it comes back too, so nobody answers half of it
        Assert.Equal([Replace, Clean, Diagnose], followUp.Issues.Select(i => i.Proposed!.Chosen));
        Assert.Equal([IssueStatus.ToReview, IssueStatus.ToReview, IssueStatus.WaitingOnCustomer], followUp.Issues.Select(i => i.Status));
        Assert.Equal(["ActionChanged", "ActionChanged"], Raised(followUp));
    }

    [Fact]
    public void An_answered_or_unmatched_action_cant_be_changed()
    {
        var followUp = _make.Sent(Calcium, Dead);
        followUp.RecordOutcome(followUp.ProposedActions[0], Says(Answer.Approved));
        Assert.Throws<RuleBroken>(() => followUp.ChangeProposedAction([followUp.Issues[0]], _make.Lookup, Office));
        _make.Book.Edit(new SetMatches(Dead.Id, []), Office);
        Assert.Throws<RuleBroken>(() => followUp.ChangeProposedAction([followUp.Issues[1]], _make.Lookup, Office));
        Assert.Equal(IssueStatus.WaitingOnCustomer, followUp.Issues[1].Status);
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
            return followUp.OptionsFor(followUp.ProposedActions[0]);
        }
    }

    [Fact]
    public void The_timeline_shows_a_shared_event_once()
    {
        var followUp = _make.Sent(Calcium, Light);
        followUp.RecordOutcome(followUp.ProposedActions[0], Says(Answer.Denied));
        Assert.Equal(["FollowUpSubmitted", "ActionProposed", "FollowUpSent", "ActionDenied", "IssueResolved", "FollowUpResolved"],
            followUp.Timeline.Select(e => e.GetType().Name));
    }
}
