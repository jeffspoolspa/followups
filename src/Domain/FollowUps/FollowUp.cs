using Domain.Catalogs;
using Domain.Events;
using static Domain.RuleBroken;

namespace Domain.FollowUps;

public sealed record Customer(string Id, string Name);

/// <summary>One stop at a customer's pool.</summary>
public sealed record Visit(string Id, DateOnly Date);

/// <summary>One submission from a visit. It holds every issue found, and its status is worked out from them.</summary>
public sealed class FollowUp
{
    private readonly List<Issue> _issues;
    private readonly List<FollowUpEvent> _history = [];
    private readonly List<DomainEvent> _raised = [];

    private FollowUp(Customer customer, Visit? visit, string? technician, bool equipmentOff, IEnumerable<Issue> issues) =>
        (Customer, Visit, Technician, EquipmentOff, _issues) = (customer, visit, technician, equipmentOff, [.. issues]);

    public Guid Id { get; } = Guid.CreateVersion7();
    public Customer Customer { get; }

    /// <summary>Empty, like the technician, when the office starts one itself.</summary>
    public Visit? Visit { get; }
    public string? Technician { get; }
    public bool EquipmentOff { get; }
    public IReadOnlyList<Issue> Issues => _issues;

    /// <summary>The follow-up it was split off, if it was.</summary>
    public Guid? SplitFrom { get; private init; }

    /// <summary>Never stored: the earliest stage any issue is at.</summary>
    public IssueStatus Status => _issues.Min(i => i.Status);

    /// <summary>Each one once, even when issues share it.</summary>
    public IReadOnlyList<ProposedAction> ProposedActions => [.. _issues.Select(i => i.Proposed).OfType<ProposedAction>().Distinct()];

    public bool Sent => _history.OfType<FollowUpSent>().Any();

    /// <summary>Only ever added to.</summary>
    public IReadOnlyList<FollowUpEvent> History => _history;

    /// <summary>What the office reads: both levels in order, each event once.</summary>
    public IReadOnlyList<DomainEvent> Timeline =>
        [.. _history.Concat<DomainEvent>(_issues.SelectMany(i => i.History)).DistinctBy(e => e.Id).OrderBy(e => e.Stamp.At).ThenBy(e => e.Id)];

    /// <summary>What has happened since the last save. The store saves these with the follow-up, in one transaction.</summary>
    public IReadOnlyList<DomainEvent> TakeRaised()
    {
        DomainEvent[] raised = [.. _raised];
        _raised.Clear();
        return raised;
    }

    public static FollowUp Submit(
        Customer customer, Visit? visit, string? technician, bool equipmentOff, IReadOnlyList<ReportedIssue> reported, Stamp stamp)
    {
        Unless(reported.Count > 0, "A follow-up needs at least one issue.");
        Unless(reported.All(r => !r.Entry.Retired), "One of those issues is no longer in the catalog.");
        var followUp = new FollowUp(customer, visit, technician, equipmentOff, reported.Select(r => new Issue(r)));
        followUp.Raise(new FollowUpSubmitted(followUp, stamp));
        followUp.Resolve([.. followUp._issues.Where(i => !i.Entry.NeedsAction)], Resolution.NoActionNeeded, stamp);
        return followUp;
    }

    // ---- Proposing -------------------------------------------------------------------------------------------------

    /// <summary>For every open issue that needs an action and has none. The result is saved, so opening a follow-up never runs it.</summary>
    public void ProposeActions(ActionLookup lookup, Stamp stamp)
    {
        var without = _issues.Where(i => i is { Status: IssueStatus.ToReview, Proposed: null }).ToList();
        Propose(without, lookup);
        foreach (var given in Sharing(without)) Raise(new ActionProposed([.. given], given.Key, stamp));
    }

    /// <summary>After a catalog change. Replaces every unanswered action, unless the follow-up was sent or is resolved.
    /// Raises ActionProposed only where the action really changed, so histories stay readable.</summary>
    public void RefreshProposedActions(ActionLookup lookup, Stamp stamp)
    {
        if (Sent || Status == IssueStatus.Resolved) return;
        var open = _issues.Where(i => i.Status == IssueStatus.ToReview).ToList();
        var before = Repropose(open, lookup);

        foreach (var given in Sharing(open))
        {
            var changed = given.Where(i => before[i]?.Matches(given.Key) != true).ToList();
            if (changed.Count > 0) Raise(new ActionProposed(changed, given.Key, stamp));
        }
    }

    /// <summary>Sets the parts, services and prices for this customer. The action itself changes only through the catalog.</summary>
    public void EditEstimate(ProposedAction proposed, IReadOnlyList<Line> lines, Stamp stamp)
    {
        var issues = Covered(proposed);
        var estimate = proposed.Estimate ?? throw new RuleBroken($"{proposed.Chosen.Name} doesn't have an estimate.");
        Unless(issues.All(i => i.Status == IssueStatus.ToReview), "An estimate can be edited only while it is to review.");
        estimate.Edit(lines);
        Raise(new EstimateEdited(issues, proposed, stamp));
    }

    /// <summary>What the customer can swap to: only actions that fix every issue sharing this one.</summary>
    public IReadOnlyList<CatalogAction> OptionsFor(ProposedAction proposed) =>
        [.. Covered(proposed).Select(i => i.Matched).Aggregate((x, y) => [.. x.IntersectBy(y.Select(a => a.Id), a => a.Id)])];

    // ---- Reviewing -------------------------------------------------------------------------------------------------

    /// <summary>Sets the right catalog issue. IssueChanged then gets it a new proposed action.</summary>
    public void CorrectIssue(Issue issue, CatalogIssue entry, Stamp stamp)
    {
        InReview([issue]);
        Unless(!entry.Retired, $"{entry.Name} is no longer in the catalog.");
        Unless(entry.Id != issue.Entry.Id, $"It is already {entry.Name}.");
        var was = issue.Entry;
        (issue.Entry, issue.Proposed, issue.Matched) = (entry, null, []);
        Raise(new IssueChanged([issue], was, entry, stamp));
        if (!entry.NeedsAction) Resolve([issue], Resolution.NoActionNeeded, stamp);
    }

    /// <summary>Not a real issue: drops its proposed action and resolves it.</summary>
    public void DismissIssue(Issue issue, Stamp stamp)
    {
        InReview([issue]);
        issue.Proposed = null;
        Resolve([issue], Resolution.NotAnIssue, stamp);
    }

    /// <summary>Undoes a dismissal, or an issue kept only on record: back to review with the best of its saved matches.
    /// An answered issue is not reopened. A declined one changes by recording the new answer.</summary>
    public void ReopenIssue(Issue issue, Stamp stamp)
    {
        Mine([issue]);
        Unless(issue is { Status: IssueStatus.Resolved, Proposed: null }, "Only an issue resolved without an answer can be reopened.");
        (issue.Status, issue.Resolution) = (IssueStatus.ToReview, null);
        issue.Proposed = issue.Matched is [var best, ..] ? new ProposedAction(best) : null;
        Raise(new IssueReopened([issue], stamp));
    }

    /// <summary>Moves issues still to review into a new follow-up for the same visit. If an action was shared across the
    /// split, each side gets its own copy.</summary>
    public FollowUp Split(IReadOnlyList<Issue> issues, Stamp stamp)
    {
        InReview(issues);
        Unless(issues.Count < _issues.Count, "At least one issue has to stay on this follow-up.");
        _issues.RemoveAll(issues.Contains);
        foreach (var shared in Sharing(issues).Where(s => _issues.Exists(i => i.Proposed == s.Key)).ToList())
        {
            var copy = shared.Key.Copy();
            foreach (var issue in shared) issue.Proposed = copy;
        }

        var split = new FollowUp(Customer, Visit, Technician, EquipmentOff, issues) { SplitFrom = Id };
        var happened = new FollowUpSplit(this, split, stamp);
        Raise(happened);
        split._history.Add(happened);   // kept on both, raised once
        ResolvedIfDone(stamp);
        return split;
    }

    // ---- Sending and answering -------------------------------------------------------------------------------------

    /// <summary>Everything to review goes to the customer as one link. From then on catalog changes no longer reach it.</summary>
    public void Send(string to, Stamp stamp)
    {
        var sending = _issues.Where(i => i.Status == IssueStatus.ToReview).ToList();
        Unless(sending.Count > 0, "There is nothing here to send.");
        foreach (var issue in sending)
        {
            Unless(issue.Proposed is not null, $"{issue.Entry.Name} has no proposed action yet.");
            Unless(issue.Proposed!.Estimate is not null, $"Approve {issue.Proposed.Chosen.Name} first. It has no estimate, so the customer isn't asked.");
            Priced(issue.Proposed);
        }
        sending.ForEach(i => i.Status = IssueStatus.WaitingOnCustomer);
        Raise(new FollowUpSent(this, to, stamp));
    }

    /// <summary>Approved: makes the action and raises ActionApproved. Denied: raises ActionDenied. A denied action can still be
    /// approved later, and its history keeps both answers. An approval stands.</summary>
    public void RecordOutcome(ProposedAction proposed, Outcome outcome)
    {
        var issues = Covered(proposed);
        var changed = proposed.Outcome?.Answer == Answer.Denied && outcome.Answer == Answer.Approved;
        Unless(proposed.Outcome is null || changed, $"{proposed.Chosen.Name} already has an answer.");
        Priced(proposed);
        if (proposed.Estimate is null)
            Unless(outcome is { How: Channel.Office, Answer: Answer.Approved }, $"{proposed.Chosen.Name} has no estimate, so the office approves it.");
        else
            Unless(outcome.How == Channel.Phone || (outcome.How == Channel.Link && (changed || issues.All(i => i.Status == IssueStatus.WaitingOnCustomer))),
                $"The customer answers {proposed.Chosen.Name}, by link once it is sent or by phone.");

        proposed.Outcome = outcome;
        var stamp = new Stamp(outcome.By, outcome.At);
        if (outcome.Answer == Answer.Approved) Raise(new ActionApproved(issues, new Action(proposed), stamp));
        else Raise(new ActionDenied(issues, proposed, stamp));
    }

    // ---- Carrying out ----------------------------------------------------------------------------------------------

    /// <summary>Ties a record in another system to every issue the action covers. Doing it again changes nothing.</summary>
    public void LinkRecord(Action action, LinkedRecord link, Stamp stamp)
    {
        var issues = _issues.Where(i => i.Action == action && !i.Links.Contains(link)).ToList();
        if (issues.Count == 0) return;
        issues.ForEach(i => i.Link(link));
        Raise(new RecordLinked(issues, link, stamp));
    }

    /// <summary>A linked record is finished in its own system. Applies to every action being carried out on it.</summary>
    /// <param name="cancelled">The job won't be done: its issues go back to review with a fresh copy of the action.</param>
    public void FinishRecord(LinkedRecord link, bool cancelled, Stamp stamp)
    {
        var finished = _issues.Where(i => i.Status == IssueStatus.InProgress && i.Links.Contains(link)).GroupBy(i => i.Action!).ToList();
        foreach (var action in finished)
        {
            Raise(new ActionFinished([.. action], action.Key, cancelled, stamp));
            // Back to review, the finished record is no longer theirs. It stays in their history.
            foreach (var issue in action.Where(i => i.Status == IssueStatus.ToReview)) issue.Unlink(link);
        }
    }

    // ---- What each event does to the issues it covers --------------------------------------------------------------

    private void Apply(ActionApproved e)
    {
        foreach (var issue in e.Issues) (issue.Status, issue.Action, issue.Resolution) = (IssueStatus.InProgress, e.Action, null);
    }

    private void Apply(ActionDenied e) => Resolve(e.Issues, Resolution.CustomerHandling, e.Stamp);

    private void Apply(ActionFinished e)
    {
        if (!e.Cancelled && e.Action.From.Chosen.WhenDone == WhenDone.Resolve)
        {
            Resolve(e.Issues, Resolution.Fixed, e.Stamp);
            return;
        }
        // Cancelled: the same action again. A diagnosis: none, until the office corrects the issue to what was found.
        var again = e.Cancelled ? e.Action.From.Copy() : null;
        foreach (var issue in e.Issues) (issue.Status, issue.Action, issue.Proposed) = (IssueStatus.ToReview, null, again);
    }

    // ---- Shared steps ----------------------------------------------------------------------------------------------

    /// <summary>Looks each issue up on its own, then has issues with the same best action share one, with its estimate.
    /// An estimate that starts blank stays one per issue, because each may need a different part.</summary>
    private void Propose(IEnumerable<Issue> issues, ActionLookup lookup)
    {
        foreach (var issue in issues)
        {
            issue.Matched = lookup.ActionsFor(issue.Entry);
            if (issue.Matched is not [var best, ..]) continue;   // no match: the office adds one to the catalog

            issue.Proposed = best is { HasEstimate: true, Template: null } ? null : _issues
                .Where(i => i.Status == IssueStatus.ToReview && i.Proposed is { Outcome: null } p && p.Chosen == best)
                .Select(i => i.Proposed).FirstOrDefault();
            issue.Proposed ??= new ProposedAction(best);
        }
    }

    /// <summary>Proposes again from nothing, and returns what each issue had. An estimate the office edited is kept if its
    /// issues still get that action.</summary>
    private Dictionary<Issue, ProposedAction?> Repropose(List<Issue> issues, ActionLookup lookup)
    {
        var before = issues.ToDictionary(i => i, i => i.Proposed);
        issues.ForEach(i => i.Proposed = null);
        foreach (var edited in issues.Where(i => before[i]?.Estimate is { Edited: true }).GroupBy(i => before[i]!).ToList())
        {
            ProposedAction? kept = null;
            foreach (var issue in edited)
                if (lookup.ActionsFor(issue.Entry) is [var best, ..] matched && best.Id == edited.Key.Chosen.Id)
                    (issue.Matched, issue.Proposed) = (matched, kept ??= new ProposedAction(best, edited.Key.Estimate));
        }
        Propose(issues.Where(i => i.Proposed is null), lookup);
        return before;
    }

    private static IEnumerable<IGrouping<ProposedAction, Issue>> Sharing(IEnumerable<Issue> issues) =>
        issues.Where(i => i.Proposed is not null).GroupBy(i => i.Proposed!);

    private void Resolve(IReadOnlyList<Issue> issues, Resolution resolution, Stamp stamp)
    {
        if (issues.Count == 0) return;
        foreach (var issue in issues) (issue.Status, issue.Resolution) = (IssueStatus.Resolved, resolution);
        Raise(new IssueResolved(issues, resolution, stamp));
        ResolvedIfDone(stamp);
    }

    private void ResolvedIfDone(Stamp stamp)
    {
        if (Status == IssueStatus.Resolved) Raise(new FollowUpResolved(this, stamp));
    }

    private void Raise(DomainEvent happened)
    {
        _raised.Add(happened);
        if (happened is FollowUpEvent mine) _history.Add(mine);
        if (happened is IssueEvent theirs)
            foreach (var issue in theirs.Issues) issue.Add(theirs);

        switch (happened)
        {
            case ActionApproved e: Apply(e); break;
            case ActionDenied e: Apply(e); break;
            case ActionFinished e: Apply(e); break;
        }
    }

    /// <summary>A customer is never asked about an estimate that is blank or free by mistake.</summary>
    private static void Priced(ProposedAction proposed) =>
        Unless(proposed.Estimate is null or { Total: > 0 }, $"Add a price to the estimate for {proposed.Chosen.Name} first.");

    private List<Issue> Covered(ProposedAction proposed)
    {
        var issues = _issues.Where(i => i.Proposed == proposed).ToList();
        Unless(issues.Count > 0, "That action isn't on this follow-up.");
        return issues;
    }

    private void Mine(IReadOnlyList<Issue> issues)
    {
        Unless(issues.Count > 0, "Pick at least one issue.");
        Unless(issues.All(_issues.Contains), "That issue isn't on this follow-up.");
    }

    private void InReview(IReadOnlyList<Issue> issues)
    {
        Mine(issues);
        Unless(issues.All(i => i.Status == IssueStatus.ToReview), "Only an issue that is to review can be changed.");
    }
}
