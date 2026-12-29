using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;
using static Domain.Tests.Make;

namespace Domain.Tests;

/// <summary>From submitted to sent.</summary>
public class ReviewTests
{
    private readonly Make _make = new();

    private static string[] Raised(FollowUp followUp) => [.. followUp.TakeRaised().Select(e => e.GetType().Name)];

    [Fact]
    public void Submitting_proposes_nothing_and_resolves_what_needs_no_action()
    {
        var followUp = Submitted(Calcium, Noisy);
        Assert.Equal(["FollowUpSubmitted", "IssueResolved"], Raised(followUp));
        Assert.Empty(followUp.ProposedActions);
        Assert.Equal((IssueStatus.Resolved, Resolution.NoActionNeeded), (followUp.Issues[1].Status, followUp.Issues[1].Resolution));
        Assert.Equal(IssueStatus.ToReview, followUp.Status);

        Assert.Equal(["FollowUpSubmitted", "IssueResolved", "FollowUpResolved"], Raised(Submitted(Noisy)));
        Assert.Throws<RuleBroken>(() => Submitted());
        Assert.Throws<RuleBroken>(() => Submitted(Calcium with { Retired = true }));
    }

    [Fact]
    public void Issues_with_the_same_best_action_share_one()
    {
        var followUp = Submitted(Calcium, Light, Dead);
        followUp.TakeRaised();
        followUp.ProposeActions(_make.Lookup, Office);
        Assert.Same(followUp.Issues[0].Proposed, followUp.Issues[1].Proposed);
        Assert.Equal([Clean, Diagnose], followUp.ProposedActions.Select(p => p.Chosen));
        Assert.Equal(["ActionProposed", "ActionProposed"], Raised(followUp));
        followUp.ProposeActions(_make.Lookup, Office);
        Assert.Empty(Raised(followUp));
    }

    [Fact]
    public void Estimates_stay_one_per_issue_and_an_unmatched_issue_gets_none()
    {
        var followUp = _make.FollowUp(Basket, Basket, Unmatched);
        Assert.Equal(2, followUp.ProposedActions.Count);
        Assert.Null(followUp.Issues[2].Proposed);
    }

    [Fact]
    public void A_catalog_change_flows_down_and_only_real_changes_are_kept_in_history()
    {
        var followUp = _make.FollowUp(Calcium, Dead);
        _make.Book.Edit(new SaveAction(Clean with { Lines = [new("Clean", 1, 60)] }), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);

        Assert.Equal(60, followUp.Issues[0].Proposed!.Total);
        Assert.Equal(["ActionProposed"], Raised(followUp));
        Assert.Single(followUp.Issues[1].History);
    }

    [Fact]
    public void A_match_added_later_reaches_the_issue_that_had_none()
    {
        var followUp = _make.FollowUp(Unmatched);
        _make.Book.Edit(new SetMatches(Unmatched.Id, [Estimate.Id]), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Equal(Estimate, followUp.Issues[0].Proposed!.Chosen);
    }

    [Fact]
    public void A_filled_in_estimate_survives_a_refresh_only_while_the_issue_still_gets_it()
    {
        var followUp = _make.FollowUp(Basket);
        followUp.FillInEstimate(followUp.ProposedActions[0], [new("SPX1600M", 1, 34.99m)], Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Equal(34.99m, followUp.ProposedActions[0].Total);

        _make.Book.Edit(new SetMatches(Basket.Id, [Diagnose.Id]), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Equal(95, followUp.ProposedActions[0].Total);
    }

    [Fact]
    public void Only_an_estimate_in_review_can_be_filled_in()
    {
        var followUp = _make.FollowUp(Calcium, Basket);
        Line[] lines = [new("SPX1600M", 1, 34.99m)];
        Assert.Throws<RuleBroken>(() => followUp.FillInEstimate(followUp.ProposedActions[0], lines, Office));
        Assert.Throws<RuleBroken>(() => followUp.FillInEstimate(followUp.ProposedActions[1], [], Office));
        Assert.Throws<RuleBroken>(() => followUp.Send("pat@example.com", Office));
        followUp.FillInEstimate(followUp.ProposedActions[1], lines, Office);
        followUp.Send("pat@example.com", Office);
        Assert.Throws<RuleBroken>(() => followUp.FillInEstimate(followUp.ProposedActions[1], lines, Office));
    }

    [Fact]
    public void A_corrected_issue_gets_a_new_action_and_leaves_the_other_alone()
    {
        var followUp = _make.FollowUp(Calcium, Light);
        var kept = followUp.Issues[0].Proposed;
        followUp.CorrectIssue(followUp.Issues[1], Dead, Office);
        followUp.ProposeActions(_make.Lookup, Office);
        Assert.Same(kept, followUp.Issues[0].Proposed);
        Assert.Equal(Diagnose, followUp.Issues[1].Proposed!.Chosen);
        Assert.Equal(["IssueChanged", "ActionProposed"], Raised(followUp));
        followUp.CorrectIssue(followUp.Issues[1], Noisy, Office);
        Assert.Equal(Resolution.NoActionNeeded, followUp.Issues[1].Resolution);
    }

    [Fact]
    public void A_dismissed_issue_can_be_reopened_with_its_action_back()
    {
        var followUp = _make.FollowUp(Calcium);
        followUp.DismissIssue(followUp.Issues[0], Office);
        Assert.Equal((Resolution.NotAnIssue, null), (followUp.Issues[0].Resolution, followUp.Issues[0].Proposed));
        Assert.Equal(["IssueResolved", "FollowUpResolved"], Raised(followUp));

        followUp.ReopenIssue(followUp.Issues[0], Office);
        Assert.Equal((IssueStatus.ToReview, Clean), (followUp.Status, followUp.Issues[0].Proposed!.Chosen));
        Assert.Throws<RuleBroken>(() => followUp.ReopenIssue(followUp.Issues[0], Office));
    }

    [Fact]
    public void A_split_moves_issues_with_their_history_and_copies_a_shared_action()
    {
        var followUp = _make.FollowUp(Calcium, Light);
        var moving = followUp.Issues[1];
        var split = followUp.Split([moving], Office);

        Assert.Equal((followUp.Id, followUp.Visit), (split.SplitFrom, split.Visit));
        Assert.Equal([moving], split.Issues);
        Assert.NotSame(followUp.Issues[0].Proposed, moving.Proposed);
        Assert.Equal(Clean, moving.Proposed!.Chosen);
        Assert.IsType<ActionProposed>(Assert.Single(moving.History));
        Assert.IsType<FollowUpSplit>(Assert.Single(split.History));
        Assert.Equal(["FollowUpSplit"], Raised(followUp));
        Assert.Empty(split.TakeRaised());
        Assert.Throws<RuleBroken>(() => split.Split([moving], Office));
    }

    [Fact]
    public void Sending_needs_an_action_the_customer_can_answer_for_every_issue()
    {
        Assert.Throws<RuleBroken>(() => _make.FollowUp(Calcium, Unmatched).Send("pat@example.com", Office));
        _make.Book.Edit(new SetMatches(Unmatched.Id, [Return.Id]), Office);
        var followUp = _make.FollowUp(Calcium, Unmatched);
        Assert.Throws<RuleBroken>(() => followUp.Send("pat@example.com", Office));
        followUp.RecordOutcome(followUp.Issues[1].Proposed!, Says(Answer.Approved, Channel.Office));
        followUp.Send("pat@example.com", Office);
        Assert.Equal([IssueStatus.WaitingOnCustomer, IssueStatus.InProgress], followUp.Issues.Select(i => i.Status));
    }
}
