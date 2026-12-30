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
        Assert.Empty(followUp.Actions);
        Assert.Equal((IssueStatus.Resolved, Resolution.NoActionNeeded), (followUp.Issues[1].Status, followUp.Issues[1].Resolution));
        Assert.Equal(IssueStatus.ToReview, followUp.Status);

        Assert.Equal(["FollowUpSubmitted", "IssueResolved", "FollowUpResolved"], Raised(Submitted(Noisy)));
        Assert.Throws<RuleBroken>(() => Submitted());
        Assert.Throws<RuleBroken>(() => Submitted(Calcium with { Retired = true }));
    }

    [Fact]
    public void An_issue_the_catalog_lacks_goes_by_its_label_and_waits_until_the_office_links_it()
    {
        static FollowUp Found(params ReportedIssue[] issues) => Domain.FollowUps.FollowUp.Submit(new Customer("1", "Pat"), null, "Alex", false, issues, Office);
        var label = _make.Book.Issues.Other(" Cracked housing ", Equipment.Id, SaltCell.Id);
        Assert.Throws<RuleBroken>(() => Found(new ReportedIssue(null, "Cracked", [])));
        Assert.Throws<RuleBroken>(() => Found(new ReportedIssue(Calcium, "", [], label)));

        var followUp = Found(new(Dead, "", []), new(null, "", [], label));
        var other = followUp.Issues[1];
        followUp.ProposeActions(_make.Lookup, Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Equal((true, false, null, "Cracked housing"), (other.NeedsLink, other.NeedsMatch, other.Action, other.Name));
        Assert.Contains("Link", Assert.Throws<RuleBroken>(() => followUp.Send(new("pat@example.com"), "key", Office)).Message);

        followUp.CorrectIssue(other, Calcium, Office);
        followUp.ProposeActions(_make.Lookup, Office);
        Assert.Equal((false, Clean, label), (other.NeedsLink, other.Action!.Chosen, other.Other));
        Assert.Null(other.History.OfType<IssueChanged>().Single().Was);
        followUp.Send(new("pat@example.com"), "key", Office);
    }

    [Fact]
    public void An_issue_the_catalog_lacks_can_be_left_out_of_what_the_customer_gets()
    {
        ReportedIssue Lacking(string label) => new(null, "", [], _make.Book.Issues.Other(label, null, null));
        var followUp = Domain.FollowUps.FollowUp.Submit(new Customer("1", "Pat"), null, "Alex", false, [new(Calcium, "", []), Lacking("Gate"), Lacking("Dog")], Office);
        followUp.ProposeActions(_make.Lookup, Office);
        followUp.SkipIssues([followUp.Issues[1]], Office);
        followUp.HandleInternally([followUp.Issues[2]], Office);
        followUp.Send(new("pat@example.com"), "key", Office);
        followUp.ReopenIssue(followUp.Issues[1], Office);
        Assert.True(followUp.Issues[1].NeedsLink);
    }

    [Fact]
    public void Other_can_be_picked_at_every_level_that_is_still_in_the_catalog()
    {
        var issues = _make.Book.Issues;
        Assert.Equal(new Other("Loose", null, null), issues.Other("Loose", null, null));
        Assert.Equal(new Other("Loose", Equipment.Id, null), issues.Other("Loose", Equipment.Id, null));
        Assert.Throws<RuleBroken>(() => issues.Other(" ", Equipment.Id, null));
        Assert.Throws<RuleBroken>(() => issues.Other("Loose", null, SaltCell.Id));
        Assert.Throws<RuleBroken>(() => issues.Other("Loose", Guid.NewGuid(), null));
        _make.Book.Edit(new SaveSubtype(SaltCell with { Retired = true }), Office);
        Assert.Throws<RuleBroken>(() => issues.Other("Loose", Equipment.Id, SaltCell.Id));
    }

    [Fact]
    public void Issues_with_the_same_best_action_share_one()
    {
        var followUp = Submitted(Calcium, Light, Dead);
        followUp.TakeRaised();
        followUp.ProposeActions(_make.Lookup, Office);
        Assert.Same(followUp.Issues[0].Action, followUp.Issues[1].Action);
        Assert.Equal([Clean, Diagnose], followUp.Actions.Select(p => p.Chosen));
        Assert.Equal(["ActionProposed", "ActionProposed"], Raised(followUp));
        followUp.ProposeActions(_make.Lookup, Office);
        Assert.Empty(Raised(followUp));
    }

    [Fact]
    public void Blank_estimates_stay_one_per_issue_and_an_unmatched_issue_gets_none()
    {
        var followUp = _make.FollowUp(Basket, Basket, Unmatched);
        Assert.Equal(2, followUp.Actions.Count);
        Assert.Null(followUp.Issues[2].Action);
    }

    [Fact]
    public void A_catalog_change_flows_down_and_only_real_changes_are_kept_in_history()
    {
        var followUp = _make.FollowUp(Calcium, Dead);
        _make.Book.Edit(new SaveTemplate(CleanLines with { Lines = [new("Clean", 1, 60, false, Listed)] }), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);

        Assert.Equal(60, followUp.Issues[0].Action!.Estimate!.Total);
        Assert.Equal(["ActionProposed"], Raised(followUp));
        Assert.Single(followUp.Issues[1].History);
    }

    [Fact]
    public void A_match_added_later_reaches_the_issue_that_had_none()
    {
        var followUp = _make.FollowUp(Unmatched);
        _make.Book.Edit(new SetMatches(Unmatched.Id, [NewBasket.Id]), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Equal(NewBasket, followUp.Issues[0].Action!.Chosen);
    }

    [Fact]
    public void An_estimate_starts_from_the_template_or_blank_and_a_return_visit_has_none()
    {
        _make.Book.Edit(new SetMatches(Unmatched.Id, [Return.Id]), Office);
        var issues = _make.FollowUp(Calcium, Basket, Unmatched).Issues;
        Assert.Equal(CleanLines.Lines, issues[0].Action!.Estimate!.Lines);
        Assert.True(issues[1].Action!.Estimate!.IsBlank);
        Assert.Null(issues[2].Action!.Estimate);
    }

    [Fact]
    public void An_edited_estimate_survives_a_refresh_only_while_its_issues_still_get_that_action()
    {
        var followUp = _make.FollowUp(Calcium, Light);
        followUp.EditEstimate(followUp.Actions[0], [new("Clean", 1, 45, false)], Office);
        followUp.TakeRaised();
        _make.Book.Edit(new SaveTemplate(CleanLines with { Lines = [new("Clean", 1, 60, false, Listed)] }), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Equal(45, Assert.Single(followUp.Actions).Estimate!.Total);
        Assert.Empty(Raised(followUp));

        _make.Book.Edit(new SetMatches(Light.Id, [Diagnose.Id]), Office);
        followUp.RefreshProposedActions(_make.Lookup, Office);
        Assert.Equal([45, 95], followUp.Actions.Select(p => p.Estimate!.Total));
        Assert.Equal(["ActionProposed"], Raised(followUp));
    }

    [Fact]
    public void An_estimate_is_edited_in_review_and_needs_a_price_before_it_is_sent()
    {
        var followUp = _make.FollowUp(Basket);
        var proposed = followUp.Actions[0];
        Assert.Throws<RuleBroken>(() => followUp.Send(new("pat@example.com"), "key", Office));
        followUp.EditEstimate(proposed, [new("SPX1600M", 1, 0, true, Listed)], Office);
        Assert.Throws<RuleBroken>(() => followUp.Send(new("pat@example.com"), "key", Office));
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(proposed, Says(Answer.Approved, Channel.Phone)));
        followUp.EditEstimate(proposed, [new("SPX1600M", 1, 34.99m, true), new("Labor", 1, 50, false, Listed)], Office);
        Assert.Contains("Pick every line", Assert.Throws<RuleBroken>(() => followUp.Send(new("pat@example.com"), "key", Office)).Message);
        followUp.EditEstimate(proposed, [new("SPX1600M", 1, 34.99m, true, Listed)], Office);
        followUp.Send(new("pat@example.com"), "key", Office);
        Assert.Throws<RuleBroken>(() => followUp.EditEstimate(proposed, [new("SPX1600M", 1, 30, true)], Office));
    }

    [Fact]
    public void A_corrected_issue_gets_a_new_action_and_leaves_the_other_alone()
    {
        var followUp = _make.FollowUp(Calcium, Light);
        var kept = followUp.Issues[0].Action;
        followUp.CorrectIssue(followUp.Issues[1], Dead, Office);
        followUp.ProposeActions(_make.Lookup, Office);
        Assert.Same(kept, followUp.Issues[0].Action);
        Assert.Equal(Diagnose, followUp.Issues[1].Action!.Chosen);
        Assert.Equal(["IssueChanged", "ActionProposed"], Raised(followUp));
        followUp.CorrectIssue(followUp.Issues[1], Noisy, Office);
        Assert.Equal(Resolution.NoActionNeeded, followUp.Issues[1].Resolution);
    }

    [Fact]
    public void A_dismissed_issue_can_be_reopened_with_its_action_back()
    {
        var followUp = _make.FollowUp(Calcium);
        followUp.DismissIssue(followUp.Issues[0], Office);
        Assert.Equal((Resolution.NotAnIssue, null), (followUp.Issues[0].Resolution, followUp.Issues[0].Action));
        Assert.Equal(["IssueResolved", "FollowUpResolved"], Raised(followUp));

        followUp.ReopenIssue(followUp.Issues[0], Office);
        Assert.Equal((IssueStatus.ToReview, Clean), (followUp.Status, followUp.Issues[0].Action!.Chosen));
        Assert.Throws<RuleBroken>(() => followUp.ReopenIssue(followUp.Issues[0], Office));
    }

    [Fact]
    public void Declined_before_it_was_sent_goes_back_to_review()
    {
        var followUp = _make.FollowUp(Calcium);
        followUp.RecordOutcome(followUp.Actions[0], Says(Answer.Denied, Channel.Phone));
        followUp.ReopenIssue(followUp.Issues[0], Office);
        Assert.Equal(IssueStatus.ToReview, followUp.Status);
        followUp.Send(new("pat@example.com"), "key", Office);
    }

    [Fact]
    public void What_is_skipped_or_handled_internally_is_left_out_of_what_is_sent()
    {
        var followUp = _make.FollowUp(Calcium, Light, Dead, Unmatched);
        followUp.HandleInternally([followUp.Issues[1], followUp.Issues[3]], Office);
        followUp.SkipIssues([followUp.Issues[2]], Office);
        Assert.Equal(["IssueHandledInternally", "IssueResolved"], Raised(followUp));
        Assert.NotSame(followUp.Issues[0].Action, followUp.Issues[1].Action);
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(followUp.Issues[1].Action!, Says(Answer.Approved, Channel.Phone)));

        followUp.Send(new("pat@example.com"), "key", Office);
        Assert.Equal([IssueStatus.WaitingOnCustomer, IssueStatus.InProgress, IssueStatus.Resolved, IssueStatus.InProgress], followUp.Issues.Select(i => i.Status));
        Assert.Throws<RuleBroken>(() => followUp.HandleInternally([followUp.Issues[0]], Office));
        Assert.Throws<RuleBroken>(() => followUp.MarkDone(followUp.Issues[0], Office));

        followUp.MarkDone(followUp.Issues[1], Office);
        Assert.Equal((Resolution.Fixed, ActionStatus.Completed, false), (followUp.Issues[1].Resolution, followUp.Issues[1].Action!.Status, followUp.Issues[1].CanReopen));
        followUp.ReopenIssue(followUp.Issues[3], Office);
        followUp.ReopenIssue(followUp.Issues[2], Office);
        Assert.Equal((IssueStatus.ToReview, Diagnose), (followUp.Issues[2].Status, followUp.Issues[2].Action!.Chosen));
        Assert.Equal((IssueStatus.ToReview, false), (followUp.Issues[3].Status, followUp.Issues[3].Internal));
    }

    [Fact]
    public void An_action_with_no_estimate_starts_as_a_visit_and_its_log_decides_what_is_next()
    {
        _make.Book.Edit(new SetMatches(Unmatched.Id, [Return.Id]), Office);
        var (followUp, task) = (_make.FollowUp(Unmatched), new LinkedRecord("ION", "task", "77"));
        var (issue, action) = (followUp.Issues[0], followUp.Actions[0]);
        Assert.Throws<RuleBroken>(() => followUp.StartAction(action, Tomorrow with { Date = new(2026, 12, 28) }, Office));
        Assert.Throws<RuleBroken>(() => followUp.StartAction(action, Tomorrow with { Check = " " }, Office));
        followUp.StartAction(action, Tomorrow, Office);
        Assert.True(followUp.BeingMade(action));
        Assert.Throws<RuleBroken>(() => followUp.MarkDone(issue, Office));   // not while it is being added
        followUp.RecordIsRefused(issue.History[^1].Id, "No such customer", Office);
        Assert.Equal("No such customer", followUp.WhyNotMade(action));
        followUp.StartAction(action, Tomorrow, Office);
        var asked = issue.History[^1].Id;
        followUp.RecordIs(asked, task, Office);
        followUp.RecordIs(asked, task, Office);
        Assert.Equal((task, true, false), (action.Link, issue.Visited, followUp.CanUnlink(action)));
        Assert.Equal(["ActionStarted", "WorkOrderRefused", "ActionStarted", "RecordLinked"], Raised(followUp));

        followUp.CorrectIssue(issue, Basket, Office);   // what the log showed
        followUp.ProposeActions(_make.Lookup, Office);
        Assert.Equal((IssueStatus.ToReview, NewBasket), (issue.Status, issue.Action!.Chosen));
        Assert.Equal((Tomorrow, task), followUp.VisitFor(action.Id));
    }

    [Fact]
    public void A_visited_issue_is_marked_done_or_goes_back_to_review()
    {
        _make.Book.Edit(new SetMatches(Unmatched.Id, [Return.Id]), Office);
        var followUp = _make.FollowUp(Unmatched);
        var (issue, first) = (followUp.Issues[0], followUp.Actions[0]);
        Visit(new("ION", "task", "77"));
        followUp.ReopenIssue(issue, Office);
        Assert.Equal((IssueStatus.ToReview, ActionStatus.Proposed, null), (issue.Status, issue.Action!.Status, issue.Action.Link));
        Assert.NotSame(first, issue.Action);
        Visit(new("ION", "task", "78"));
        followUp.MarkDone(issue, Office);
        Assert.Equal((Resolution.Fixed, false), (issue.Resolution, issue.CanReopen));

        void Visit(LinkedRecord task)
        {
            followUp.StartAction(issue.Action!, Tomorrow, Office);
            followUp.RecordIs(issue.History[^1].Id, task, Office);
        }
    }

    [Fact]
    public void A_split_moves_issues_with_their_history_and_copies_a_shared_action()
    {
        var followUp = _make.FollowUp(Calcium, Light);
        var moving = followUp.Issues[1];
        var split = followUp.Split([moving], Office);

        Assert.Equal((followUp.Id, followUp.Visit), (split.SplitFrom, split.Visit));
        Assert.Equal([moving], split.Issues);
        Assert.NotSame(followUp.Issues[0].Action, moving.Action);
        Assert.Equal(Clean, moving.Action!.Chosen);
        Assert.NotSame(followUp.Issues[0].Action!.Estimate, moving.Action.Estimate);
        Assert.IsType<ActionProposed>(Assert.Single(moving.History));
        Assert.IsType<FollowUpSplit>(Assert.Single(split.History));
        Assert.Equal(["FollowUpSplit"], Raised(followUp));
        Assert.Empty(split.TakeRaised());
        Assert.Throws<RuleBroken>(() => split.Split([moving], Office));
    }

    [Fact]
    public void Sending_needs_an_action_the_customer_can_answer_for_every_issue()
    {
        Assert.Throws<RuleBroken>(() => _make.FollowUp(Calcium, Unmatched).Send(new("pat@example.com"), "key", Office));
        _make.Book.Edit(new SetMatches(Unmatched.Id, [Return.Id]), Office);
        var followUp = _make.FollowUp(Calcium, Unmatched);
        Assert.Throws<RuleBroken>(() => followUp.Send(new("pat@example.com"), "key", Office));
        Assert.Throws<RuleBroken>(() => followUp.RecordOutcome(followUp.Actions[1], Says(Answer.Approved, Channel.Phone)));
        Assert.Throws<RuleBroken>(() => followUp.StartAction(followUp.Actions[0], Tomorrow, Office));
        followUp.StartAction(followUp.Actions[1], Tomorrow, Office);
        Assert.Throws<RuleBroken>(() => followUp.StartAction(followUp.Actions[1], Tomorrow, Office));
        followUp.Send(new("pat@example.com"), "key", Office);
        Assert.Equal([IssueStatus.WaitingOnCustomer, IssueStatus.InProgress], followUp.Issues.Select(i => i.Status));
    }

    [Theory]
    [InlineData("")]
    [InlineData("pat")]
    [InlineData("pat@")]
    [InlineData("pat@example.com, lee@example.com")]
    public void It_goes_to_one_email_address(string to) => Assert.Throws<RuleBroken>(() => _make.FollowUp(Calcium).Send(new(to), "key", Office));

    [Theory]
    [InlineData("912-555-0142", "(912) 555-0142")]
    [InlineData("+1 (912) 555-0142 ", "(912) 555-0142")]
    [InlineData("555-0142", null)]
    [InlineData("912-555-0142 ext 3", null)]
    [InlineData("112-555-0142", null)]
    [InlineData("912-555-0142, 912-555-0143", null)]
    public void It_can_go_as_a_text_to_one_phone_number(string typed, string? written)
    {
        var followUp = _make.FollowUp(Calcium);
        if (written is null) Assert.Throws<RuleBroken>(() => followUp.Send(new(null, typed), "key", Office));
        else
        {
            followUp.Send(new(" ", typed), "key", Office);
            Assert.Equal(new SendTo(null, written), followUp.History.OfType<FollowUpSent>().Single().To);
        }
    }
}
