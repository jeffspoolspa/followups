using Domain.Catalogs;
using Domain.Events;
using static Domain.RuleBroken;

namespace Domain.FollowUps;

public sealed record Customer(string Id, string Name);

/// <summary>One stop at a customer's pool, confirmed by a person. Its log stays in the other system.</summary>
public sealed record Visit(LinkedRecord Link, DateOnly Date, string Technician);

/// <summary>Someone who does visits, as the other system knows them.</summary>
public sealed record Person(LinkedRecord Link, string Name);

/// <summary>One submission from a visit. It holds every issue found, and its status is worked out from them.</summary>
public sealed class FollowUp
{
    private readonly List<Issue> _issues;
    private readonly List<FollowUpEvent> _history = [];
    private readonly List<DomainEvent> _raised = [];

    private FollowUp(Customer customer, Visit? visit, string? technician, bool equipmentOff, IEnumerable<Issue> issues) =>
        (Customer, Visit, Technician, EquipmentOff, _issues) = (customer, visit, technician, equipmentOff, [.. issues]);

    public Guid Id { get; private init; } = Guid.CreateVersion7();

    /// <summary>Goes up by one with every save, so a change made from an older page is refused. 0 until it is first saved.</summary>
    public int Version { get; private init; }
    public Customer Customer { get; }

    /// <summary>Empty until someone confirms which visit it came from.</summary>
    public Visit? Visit { get; private set; }

    /// <summary>Who submitted it. Empty when the office starts one itself.</summary>
    public string? Technician { get; }
    public bool EquipmentOff { get; }
    public IReadOnlyList<Issue> Issues => _issues;

    /// <summary>The follow-up it was split off, if it was.</summary>
    public Guid? SplitFrom { get; private init; }

    /// <summary>Never stored: the earliest stage any issue is at.</summary>
    public IssueStatus Status => _issues.Min(i => i.Status);

    /// <summary>Each one once, even when issues share it.</summary>
    public IReadOnlyList<Action> Actions => [.. _issues.Select(i => i.Action).OfType<Action>().Distinct()];

    public bool Sent => _history.OfType<FollowUpSent>().Any();

    /// <summary>The random end of the customer's link, which is all that opens their page. Empty until it is sent.</summary>
    public string? LinkKey { get; private set; }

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

    /// <param name="id">An imported one, and one from the technicians' form, brings its own, so it can't come in twice.</param>
    public static FollowUp Submit(
        Customer customer, Visit? visit, string? technician, bool equipmentOff, IReadOnlyList<ReportedIssue> reported, Stamp stamp, Guid? id = null)
    {
        Unless(customer.Id.Length > 0 && customer.Name.Length > 0, "A follow-up needs a customer.");
        Unless(reported.Count > 0, "A follow-up needs at least one issue.");
        Unless(reported.All(r => r.Entry is not { Retired: true }), "One of those issues is no longer in the catalog.");
        Unless(reported.All(r => r.Entry is null == r.Other is not null), "An issue is picked from the catalog, or is Other.");
        var followUp = new FollowUp(customer, visit, technician, equipmentOff, reported.Select(r => new Issue(r))) { Id = id ?? Guid.CreateVersion7() };
        followUp.Raise(new FollowUpSubmitted(followUp.Id, stamp));
        followUp.Resolve([.. followUp._issues.Where(i => i.Entry is { NeedsAction: false })], Resolution.NoActionNeeded, stamp);
        return followUp;
    }

    /// <summary>As the store saved it, with its history and its issues' in the order they happened.</summary>
    public static FollowUp Restore(Guid id, int version, Customer customer, Visit? visit, string? technician, bool equipmentOff, Guid? splitFrom, string? linkKey,
        IReadOnlyList<Issue> issues, IEnumerable<DomainEvent> history)
    {
        var followUp = new FollowUp(customer, visit, technician, equipmentOff, issues) { Id = id, Version = version, SplitFrom = splitFrom, LinkKey = linkKey };
        foreach (var happened in history)
            if (happened is FollowUpEvent mine) followUp._history.Add(mine);
            else if (happened is IssueEvent theirs) foreach (var issue in theirs.Issues) issue.Add(theirs);
        return followUp;
    }

    // ---- Proposing -------------------------------------------------------------------------------------------------

    /// <summary>For every open issue that needs an action and has none. The result is saved, so opening a follow-up never runs it.</summary>
    public void ProposeActions(ActionLookup lookup, Stamp stamp)
    {
        var without = _issues.Where(i => i is { Status: IssueStatus.ToReview, Action: null }).ToList();
        Propose(without, lookup);
        foreach (var given in Sharing(without)) Raise(new ActionProposed([.. given], given.Key, stamp));
    }

    /// <summary>After a catalog change. Replaces every unanswered action, unless the follow-up was sent or is resolved.
    /// Raises ActionProposed only where the action really changed, so histories stay readable.</summary>
    /// <returns>False when nothing here is different, so there is nothing to save.</returns>
    public bool RefreshProposedActions(ActionLookup lookup, Stamp stamp)
    {
        if (Sent || Status == IssueStatus.Resolved) return false;
        var open = _issues.Where(i => i.Status == IssueStatus.ToReview).ToList();
        var matched = open.ToDictionary(i => i, i => i.Matched);
        var before = Repropose(open, lookup);

        foreach (var given in Sharing(open).ToList())
        {
            if (before[given.First()] is { } was && was.Same(given.Key) && open.Where(i => before[i] == was).SequenceEqual(given))
            {
                foreach (var issue in given) issue.Action = was;
                continue;
            }
            var changed = given.Where(i => before[i]?.Matches(given.Key) != true).ToList();
            if (changed.Count > 0) Raise(new ActionProposed(changed, given.Key, stamp));
        }
        return open.Any(i => i.Action != before[i] || !i.Matched.SequenceEqual(matched[i]));
    }

    /// <summary>Sets the parts, services and prices for this customer. The action itself changes only through the catalog.</summary>
    public void EditEstimate(Action action, IReadOnlyList<Line> lines, Stamp stamp)
    {
        var issues = Covered(action);
        var estimate = action.Estimate ?? throw new RuleBroken($"{action.Chosen.Name} doesn't have an estimate.");
        Unless(issues.All(i => i.Status == IssueStatus.ToReview), "An estimate can be edited only while it is to review.");
        NotBeingMade(issues);
        estimate.Edit(lines);
        Raise(new EstimateEdited(issues, action, stamp));
    }

    /// <summary>What the customer can swap to: only actions that fix every issue sharing this one.</summary>
    public IReadOnlyList<CatalogAction> OptionsFor(Action action) =>
        [.. Covered(action).Select(i => i.Matched).Aggregate((x, y) => [.. x.IntersectBy(y.Select(a => a.Id), a => a.Id)])];

    // ---- Reviewing -------------------------------------------------------------------------------------------------

    /// <summary>Sets the right catalog issue: also from what a visit found, and the first one for an issue that came in as Other.
    /// IssueChanged then gets it a new proposed action.</summary>
    public void CorrectIssue(Issue issue, CatalogIssue entry, Stamp stamp)
    {
        Mine([issue]);
        if (!issue.Visited) InReview([issue]);
        Unless(!entry.Retired, $"{entry.Name} is no longer in the catalog.");
        Unless(entry.Id != issue.Entry?.Id, $"It is already {entry.Name}.");
        var was = issue.Entry;
        (issue.Entry, issue.Status, issue.Action, issue.Matched) = (entry, IssueStatus.ToReview, null, []);
        Raise(new IssueChanged([issue], was, entry, stamp));
        if (!entry.NeedsAction) Resolve([issue], Resolution.NoActionNeeded, stamp);
    }

    /// <summary>Not a real issue: drops its proposed action and resolves it.</summary>
    public void DismissIssue(Issue issue, Stamp stamp)
    {
        InReview([issue]);
        issue.Action = null;
        Resolve([issue], Resolution.NotAnIssue, stamp);
    }

    /// <summary>Real, but nothing will be done about it: drops its proposed action and resolves it, so the customer isn't asked.</summary>
    public void SkipIssues(IReadOnlyList<Issue> issues, Stamp stamp)
    {
        InReview(issues);
        foreach (var issue in issues) issue.Action = null;
        Resolve(issues, Resolution.Skipped, stamp);
    }

    /// <summary>The office takes care of these without asking the customer. They stay open until it says they are done.</summary>
    public void HandleInternally(IReadOnlyList<Issue> issues, Stamp stamp)
    {
        InReview(issues);
        Unshare(issues, _issues.Except(issues));
        Raise(new IssueHandledInternally(issues, stamp));
    }

    /// <summary>What the office took care of, or sent someone for, is done, for every issue sharing its action.</summary>
    public void MarkDone(Issue issue, Stamp stamp)
    {
        Mine([issue]);
        Unless(issue is { Status: IssueStatus.InProgress, Internal: true } or { Visited: true }, "Only an issue the office is handling can be marked done here.");
        if (issue.Action is { } action) action.Status = ActionStatus.Completed;
        Resolve(Together(issue), Resolution.Fixed, stamp);
    }

    /// <summary>Undoes how an issue ended, for every issue sharing its action. A declined one waits on its customer again if they
    /// were sent it, so they can still answer. Anything else goes back to review.</summary>
    public void ReopenIssue(Issue issue, Stamp stamp)
    {
        Mine([issue]);
        Unless(issue.CanReopen, "Only an issue that was declined, dismissed, skipped, handled internally or visited can be reopened.");
        var (issues, to) = (Together(issue), issue.Declined && (Sent || SentThere(issue.Action!) is not null) ? IssueStatus.WaitingOnCustomer : IssueStatus.ToReview);
        if (issue.Visited)
        {
            var again = issue.Action!.Copy();   // the visit it had stays in the history
            foreach (var each in issues) each.Action = again;
        }
        else if (issue.Action is { } action)
        {
            action.Status = ActionStatus.Proposed;
            if (action.Estimate is { } estimate) estimate.Outcome = null;   // the history keeps it
        }
        else issue.Action = issue.Matched is [var best, ..] ? new Action(best) : null;
        foreach (var each in issues) (each.Status, each.Resolution) = (to, null);
        Raise(new IssueReopened(issues, stamp));
    }

    /// <summary>Moves issues still to review into a new follow-up for the same visit. If an action was shared across the
    /// split, each side gets its own copy.</summary>
    public FollowUp Split(IReadOnlyList<Issue> issues, Stamp stamp)
    {
        InReview(issues);
        Unless(issues.Count < _issues.Count, "At least one issue has to stay on this follow-up.");
        _issues.RemoveAll(issues.Contains);
        Unshare(issues, _issues);

        var split = new FollowUp(Customer, Visit, Technician, EquipmentOff, issues) { SplitFrom = Id };
        var happened = new FollowUpSplit(Id, split.Id, stamp);
        Raise(happened);
        split._history.Add(happened);   // kept on both, raised once
        ResolvedIfDone(stamp);
        return split;
    }

    /// <summary>An office note, kept in the history with who wrote it and when.</summary>
    public void AddNote(string text, Stamp stamp)
    {
        Unless(text.Trim().Length > 0, "Write something in the note.");
        Raise(new NoteAdded(Id, text.Trim(), stamp));
    }

    // ---- Talking with the customer ---------------------------------------------------------------------------------

    private const int LongestText = 1000;

    /// <summary>Where it went, which is where the customer replies from. Sent more than once, the latest of each.</summary>
    public SendTo? SentTo => Sent ? _history.OfType<FollowUpSent>().Select(e => e.To).Aggregate((was, now) => new(now.Email ?? was.Email, now.Phone ?? was.Phone)) : null;

    /// <summary>When it first went, which is where its conversation starts.</summary>
    public DateTimeOffset? SentAt => _history.OfType<FollowUpSent>().FirstOrDefault()?.Stamp.At;

    /// <summary>What it sent the customer, oldest first: the follow-up itself, each time it went, and what the office wrote. An email
    /// that answers one of these is about this follow-up.</summary>
    public IReadOnlyList<Guid> Outgoing => [.. _history.Select(e => e switch { FollowUpSent s => s.Id, MessageWritten m => m.MessageId, _ => (Guid?)null }).OfType<Guid>()];

    /// <summary>Where the office can write to the customer this way.</summary>
    public string AddressFor(Way way)
    {
        Unless(SentTo is not null, "Send the follow-up first.");
        return way switch
        {
            Way.Text => SentTo!.Phone ?? throw new RuleBroken("This follow-up wasn't sent to a phone number."),
            Way.Email => SentTo!.Email ?? throw new RuleBroken("This follow-up wasn't sent to an email address."),
            _ => throw new RuleBroken("Calls can't be made from here."),
        };
    }

    /// <summary>What the office wrote, as it can go.</summary>
    public static string Checked(Way way, string text)
    {
        text = text.Trim();
        Unless(text.Length > 0, "Write something first.");
        Unless(way != Way.Text || text.Length <= LongestText, $"A text can have {LongestText} characters at most. Send this by email.");
        return text;
    }

    /// <summary>It went. Doing it again changes nothing.</summary>
    public void MessageSent(Guid messageId, Way way, Stamp stamp)
    {
        if (_history.OfType<MessageWritten>().All(e => e.MessageId != messageId)) Raise(new MessageWritten(Id, messageId, way, stamp));
    }

    // ---- Its visit -------------------------------------------------------------------------------------------------

    private static readonly TimeZoneInfo OfficeTime = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private const int DaysAround = 3;

    /// <summary>The day it was submitted, where the office is.</summary>
    public DateOnly ReportedOn => OfficeDay(Timeline[0].Stamp.At);

    /// <summary>The day it is where the office is.</summary>
    public static DateOnly OfficeDay(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, OfficeTime).DateTime);

    /// <summary>The days its visit could have been on.</summary>
    public (DateOnly From, DateOnly To) VisitWindow => (ReportedOn.AddDays(-DaysAround), ReportedOn.AddDays(DaysAround));

    /// <summary>The likeliest visit first: nearest the day it was reported, then by the technician who reported it.</summary>
    public IEnumerable<T> Closest<T>(IEnumerable<T> found, Func<T, Visit> visit) => found
        .OrderBy(f => Math.Abs(visit(f).Date.DayNumber - ReportedOn.DayNumber))
        .ThenByDescending(f => Technician is not null && FirstName(visit(f).Technician).Equals(FirstName(Technician), StringComparison.OrdinalIgnoreCase));

    private const int DaysAhead = 60;

    /// <summary>The days a visit to move could be on.</summary>
    public (DateOnly From, DateOnly To) MoveWindow(DateOnly today) => (Visit is { } its && its.Date < today ? its.Date : today, today.AddDays(DaysAhead));

    /// <summary>The visits that can be moved: its own first, even if its day has passed, then the ones to come.</summary>
    /// <param name="notLogged">One a technician already logged stays where it is.</param>
    public IEnumerable<T> ToMove<T>(IEnumerable<T> notLogged, Func<T, Visit> visit, DateOnly today) => notLogged
        .Where(v => visit(v).Date >= today || visit(v).Link == Visit?.Link)
        .OrderByDescending(v => visit(v).Link == Visit?.Link).ThenBy(v => visit(v).Date);

    private static string FirstName(string name) => name.Split(' ')[0];

    /// <summary>A wrong pick is replaced by linking the right one. Linking the same one again changes nothing.</summary>
    public void LinkVisit(Visit visit, Stamp stamp)
    {
        if (Visit == visit) return;
        Visit = visit;
        Raise(new VisitLinked(Id, visit, stamp));
    }

    // ---- Its work orders -------------------------------------------------------------------------------------------

    /// <summary>How long before it was reported a work order can be and still be brought up. An estimate can be older.</summary>
    private const int DaysBefore = 30;

    /// <summary>How far back to look.</summary>
    public DateOnly WorkOrdersSince => ReportedOn.AddYears(-1);

    /// <summary>To review and with something on it, but not linked yet, so it may already be in the other system.</summary>
    public IReadOnlyList<Action> ToCheck => [.. Actions.Where(a => a is { Link: null, Estimate.IsBlank: false } && Covered(a).All(i => i.Status == IssueStatus.ToReview))];

    /// <summary>What was found that the office hasn't answered yet, likeliest first.</summary>
    public IReadOnlyList<LinkedRecord> PossibleMatches(Action action)
    {
        var issues = Covered(action);
        if (action.Link is not null || issues.Any(i => i.Status != IssueStatus.ToReview)) return [];
        return [.. issues.SelectMany(i => i.History.OfType<WorkOrdersFound>().LastOrDefault()?.Records ?? []).Distinct().Except(Answered(issues))];
    }

    /// <summary>Likeliest first: the ones with a part or service this estimate has, then the newest.</summary>
    public static IEnumerable<ListedWorkOrder> Likeliest(Action action, IEnumerable<ListedWorkOrder> found)
    {
        var ours = (action.Estimate?.Lines ?? []).Select(l => l.Listed).OfType<LinkedRecord>().ToHashSet();
        return found.OrderByDescending(w => w.Lines.Any(l => l.Listed is { } item && ours.Contains(item))).ThenByDescending(w => w.Date);
    }

    /// <summary>What the other system has for this customer. Only what is new to the office is brought up, and nothing links itself.</summary>
    public void MatchesFound(Action action, IReadOnlyList<ListedWorkOrder> found, Stamp stamp)
    {
        if (!ToCheck.Contains(action)) return;
        var issues = Covered(action);
        List<LinkedRecord> now = [.. Likeliest(action, found.Where(w => w.Stage == WorkStage.Estimate || w.Date >= ReportedOn.AddDays(-DaysBefore)))
            .Select(w => w.Link).Except(Answered(issues))];
        if (!now.ToHashSet().SetEquals(PossibleMatches(action))) Raise(new WorkOrdersFound(issues, action, now, stamp));
    }

    /// <summary>None of what was found is for this estimate.</summary>
    public void DismissMatches(Action action, Stamp stamp)
    {
        var possible = PossibleMatches(action);
        Unless(possible.Count > 0, "There are no possible matches to answer.");
        Raise(new MatchesDismissed(Covered(action), action, possible, stamp));
    }

    /// <summary>The office confirms this one is for the action. An estimate replaces ours, because it is the one
    /// that becomes the work order. If the customer was already sent it, its issues wait on them. Work that is already scheduled or done needs no answer.</summary>
    public void LinkWorkOrder(Action action, ListedWorkOrder found, Stamp stamp)
    {
        var issues = Covered(action);
        if (action.Link == found.Link) return;
        Unless(action.Estimate is not null, $"{action.Chosen.Name} has a visit, not a work order.");
        var reviewing = issues.All(i => i.Status == IssueStatus.ToReview);
        Unless(reviewing || action is { Status: ActionStatus.InProgress, Link: null }, $"{action.Chosen.Name} can't be linked now.");
        if (reviewing) NotBeingMade(issues);
        action.Link = null;   // a wrong pick is replaced
        LinkRecord(action, found.Link, stamp);

        if (found.Stage == WorkStage.Estimate)
        {
            if (!reviewing) return;
            TakeLines(action, found, stamp);
            NoticeSent(action, found, stamp);
            return;
        }
        Start(issues, action);
        if (found.Stage == WorkStage.Done) FinishRecord(found.Link, cancelled: false, stamp);
    }

    /// <summary>Linked and still to review, so the other system may send it. Also one marked sent on Dec 30, 2026, before that had its own event.</summary>
    public IReadOnlyList<Action> LinkedToReview => [.. Actions.Where(a => a is { Link: not null, Estimate: not null } && Covered(a).All(i => i.Status == IssueStatus.ToReview
        || (i.Status == IssueStatus.WaitingOnCustomer && !Sent && SentThere(a) is null)))];

    /// <summary>Marks a linked estimate the other system sent, whether before or after it was linked. Doing it again changes nothing.</summary>
    /// <param name="now">The linked one, as the other system has it now.</param>
    public void NoticeSent(Action action, ListedWorkOrder now, Stamp stamp)
    {
        if (now is not { Stage: WorkStage.Estimate, Sent: { } sent } || action.Link != now.Link || !LinkedToReview.Contains(action)) return;
        TakeLines(action, now, stamp);
        Raise(new LinkedEstimateSent(Covered(action), action, now.Link, sent, stamp));
    }

    /// <summary>One with nothing priced on it yet leaves ours as it is.</summary>
    private void TakeLines(Action action, ListedWorkOrder theirs, Stamp stamp)
    {
        if (theirs.Lines.Sum(l => l.Quantity * l.Price) > 0 && !action.Estimate!.Lines.SequenceEqual(theirs.Lines)) EditEstimate(action, theirs.Lines, stamp);
    }

    /// <summary>A line typed by hand has to be picked before the estimate goes out, unless a linked one already is the work order it becomes.</summary>
    public static bool NeedsPicking(Action action) => action is { Link: null, Estimate.NeedsPicking: true };

    /// <summary>The day the customer was sent this estimate from the other system. Null if it is ours to send, or was sent from here.</summary>
    public DateOnly? SentThere(Action action) =>
        action.Link is { } link ? Covered(action)[0].History.OfType<LinkedEstimateSent>().LastOrDefault(e => e.Link == link)?.Sent : null;

    /// <summary>The link came from the office and no answer rests on it, so it can be undone. Not once we sent the customer the estimate.</summary>
    public bool CanUnlink(Action action) => action is { Link: not null, Estimate: { Outcome: null } }
        && (SentThere(action) is not null || Covered(action).All(i => i.Status != IssueStatus.WaitingOnCustomer));

    /// <summary>It was the wrong one. If linking it moved the issues, they go back to review.</summary>
    public void UnlinkRecord(Action action, Stamp stamp)
    {
        var issues = Covered(action);
        Unless(CanUnlink(action), $"{action.Chosen.Name} can't be unlinked now.");
        var link = action.Link!;
        action.Link = null;
        if (!issues[0].Internal)
        {
            action.Status = ActionStatus.Proposed;
            foreach (var issue in issues) (issue.Status, issue.Resolution) = (IssueStatus.ToReview, null);
        }
        Raise(new RecordUnlinked(issues, action, link, stamp));
    }

    /// <summary>Puts our estimate in the other system too. Approved, that one becomes the work order instead of a new one. An approved one whose
    /// work order was refused is asked for again.</summary>
    public void AskWorkOrder(Action action, Stamp stamp)
    {
        if (action.Status != ActionStatus.InProgress || WhyNotMade(action) is null) InReview(Covered(action));
        Unless(action.Estimate is not null, $"{action.Chosen.Name} doesn't have an estimate.");
        Unless(action.Link is null, $"{action.Chosen.Name} is already linked.");
        Ready(action);
        Raise(new WorkOrderAsked(Covered(action), action, stamp));
    }

    /// <summary>The action still waiting for the work order or task this event asked for. Null once it has one, was refused one, or was dropped.</summary>
    public Action? WaitsFor(Guid asked) => Actions.FirstOrDefault(a => a.Link is null && LastAbout(Covered(a)[0])?.Id == asked);

    /// <summary>Its work order or task was asked for and there is no answer yet.</summary>
    public bool BeingMade(Action action) => action.Link is null && LastAbout(Covered(action)[0]) is WorkOrderAsked or EstimateApproved or ActionStarted;

    /// <summary>Why the last one asked for wasn't made. Null if it was, or none was asked for.</summary>
    public string? WhyNotMade(Action action) => action.Link is null && LastAbout(Covered(action)[0]) is WorkOrderRefused refused ? refused.Why : null;

    /// <summary>The work order or task this event asked for. Doing it again changes nothing.</summary>
    public void RecordIs(Guid asked, LinkedRecord made, Stamp stamp)
    {
        if (WaitsFor(asked) is { } action) LinkRecord(action, made, stamp);
    }

    public void RecordIsRefused(Guid asked, string why, Stamp stamp)
    {
        if (WaitsFor(asked) is { } action) Raise(new WorkOrderRefused(Covered(action), action, why, stamp));
    }

    internal static IssueEvent? LastAbout(Issue issue) => issue.History.LastOrDefault(e =>
        e is WorkOrderAsked or WorkOrderRefused or RecordLinked or RecordUnlinked or EstimateApproved or ActionStarted or IssueReopened or IssueChanged or ActionFinished);

    /// <summary>Dismissed for these issues, or linked to another action here.</summary>
    private IEnumerable<LinkedRecord> Answered(IReadOnlyList<Issue> issues) =>
        issues.SelectMany(i => i.History.OfType<MatchesDismissed>()).SelectMany(e => e.Records).Concat(Actions.Select(a => a.Link).OfType<LinkedRecord>());

    private static void NotBeingMade(IReadOnlyList<Issue> issues) =>
        Unless(!issues.Any(i => i.Action is { Link: null } && LastAbout(i) is WorkOrderAsked), "Its estimate is being added. Try again in a minute.");

    // ---- Sending and answering -------------------------------------------------------------------------------------

    /// <summary>Everything to review goes to the customer as one link. From then on catalog changes no longer reach it.</summary>
    /// <param name="linkKey">Long and random, so it can't be guessed.</param>
    public void Send(SendTo to, string linkKey, Stamp stamp)
    {
        to = SendTo.Checked(to.Email, to.Phone);
        var sending = _issues.Where(i => i.Status == IssueStatus.ToReview).ToList();
        Unless(sending.Count > 0, "There is nothing here to send.");
        foreach (var issue in sending)
        {
            Unless(issue.Entry is not null, "Link every issue to the catalog first.");
            Unless(issue.Action is not null, $"{issue.Name} has no proposed action yet.");
            Unless(issue.Action!.Estimate is not null, $"Start {issue.Action.Chosen.Name} first. It has no estimate, so the customer isn't asked.");
            Ready(issue.Action);
        }
        sending.ForEach(i => i.Status = IssueStatus.WaitingOnCustomer);
        LinkKey ??= linkKey;
        Raise(new FollowUpSent(Id, to, stamp));
    }

    /// <summary>The customer's answer to an estimate. Approved, its action goes ahead, and that stands. A denied one
    /// can be reopened and answered again, and the history keeps both answers.</summary>
    public void RecordOutcome(Action action, Outcome outcome)
    {
        var issues = Covered(action);
        var estimate = action.Estimate ?? throw new RuleBroken($"{action.Chosen.Name} has no estimate to answer. The office starts it.");
        Unless(estimate.Outcome is null, $"The estimate for {action.Chosen.Name} already has an answer.");
        Unless(issues.All(i => i.Status is IssueStatus.ToReview or IssueStatus.WaitingOnCustomer), $"The office is handling {action.Chosen.Name}, so there is no answer to record.");
        Unless(outcome.How == Channel.Phone || issues.All(i => i.Status == IssueStatus.WaitingOnCustomer),
            $"The customer can answer {action.Chosen.Name} by link only once it is sent.");
        Ready(action);

        estimate.Outcome = outcome;
        var stamp = new Stamp(outcome.By, outcome.At);
        if (outcome.Answer == Answer.Approved) Raise(new EstimateApproved(issues, action, outcome, stamp));
        else Raise(new EstimateDenied(issues, action, outcome, stamp));
    }

    /// <summary>The office starts an action that has no estimate, such as a quality control visit. The customer isn't asked.
    /// One the other system refused can be started again.</summary>
    public void StartAction(Action action, ToolInput input, Stamp stamp)
    {
        var issues = Covered(action);
        Unless(action.Estimate is null, $"{action.Chosen.Name} goes ahead once the customer approves its estimate.");
        Unless(action.Status == ActionStatus.Proposed || WhyNotMade(action) is not null, $"{action.Chosen.Name} has already started.");
        Unless(input.For == action.Chosen.Tool, $"{action.Chosen.Name} isn't started that way.");
        Raise(new ActionStarted(issues, action, input.Checked(OfficeDay(stamp.At)), stamp));
    }

    /// <summary>What an action here was last started with, and its record once there is one. Also for one since replaced, so its log can still be read.</summary>
    public (ToolInput Input, LinkedRecord? Record)? StartOf(Guid actionId) =>
        Timeline.OfType<ActionStarted>().LastOrDefault(e => e.Action.Id == actionId) is { } started
            ? (started.Input, Timeline.OfType<RecordLinked>().LastOrDefault(e => e.Action.Id == actionId)?.Link) : null;

    // ---- Carrying out ----------------------------------------------------------------------------------------------

    /// <summary>Ties an action to its work order, task or visit. Doing it again changes nothing. A new note has nothing left to wait for, so that finishes it.</summary>
    public void LinkRecord(Action action, LinkedRecord link, Stamp stamp)
    {
        var issues = Covered(action);
        if (action.Link == link) return;
        Unless(action.Link is null && (action.Status == ActionStatus.InProgress || issues.All(i => i.Status == IssueStatus.ToReview)), $"{action.Chosen.Name} can't be linked to {link.Kind} {link.Id}.");
        Unless(action.Estimate is null || Actions.All(a => a.Link != link), $"Another action is already linked to {link.Kind} {link.Id}.");
        action.Link = link;
        Raise(new RecordLinked(issues, action, link, stamp));
        if (action.Estimate is not null || StartOf(action.Id)?.Input is not { } input) return;
        if (input is TaskNoteInput) Raise(new ActionFinished(issues, action, Cancelled: false, stamp));
        if (input is RescheduleInput moved && Visit?.Link == link) LinkVisit(new(link, moved.Date, moved.Technician.Name), stamp);   // so its log is looked for on the new day
    }

    /// <summary>The linked record is finished in its own system. Doing it again changes nothing.</summary>
    /// <param name="cancelled">The job won't be done: its issues go back to review with a fresh copy of the action.</param>
    public void FinishRecord(LinkedRecord link, bool cancelled, Stamp stamp)
    {
        if (Actions.FirstOrDefault(a => a.Link == link && a.Status == ActionStatus.InProgress) is { } action)
            Raise(new ActionFinished(Covered(action), action, cancelled, stamp));
    }

    // ---- What each event does to the action and the issues it covers -----------------------------------------------

    private static void Start(IReadOnlyList<Issue> issues, Action? action)
    {
        if (action is not null) action.Status = ActionStatus.InProgress;
        foreach (var issue in issues) (issue.Status, issue.Resolution) = (IssueStatus.InProgress, null);
    }

    private void Finish(ActionFinished e)
    {
        if (!e.Cancelled)
        {
            e.Action.Status = ActionStatus.Completed;
            Resolve(e.Issues, Resolution.Fixed, e.Stamp);
            return;
        }
        var again = e.Action.Copy();
        foreach (var issue in e.Issues) (issue.Status, issue.Action) = (IssueStatus.ToReview, again);
    }

    // ---- Shared steps ----------------------------------------------------------------------------------------------

    /// <summary>Looks each issue up on its own, then has issues with the same best action share one, with its estimate.
    /// An estimate that starts blank stays one per issue, because each may need a different part.</summary>
    private void Propose(IEnumerable<Issue> issues, ActionLookup lookup)
    {
        foreach (var issue in issues)
        {
            issue.Matched = issue.Entry is null ? [] : lookup.ActionsFor(issue.Entry);
            if (issue.Matched is not [var best, ..]) continue;   // no match: the office adds one to the catalog

            issue.Action = best is { Tool: Tool.CreateEstimate, Template: null } ? null : _issues
                .Where(i => i.Status == IssueStatus.ToReview && i.Action?.Chosen == best)
                .Select(i => i.Action).FirstOrDefault();
            issue.Action ??= new Action(best);
        }
    }

    /// <summary>Proposes again from nothing, and returns what each issue had. An estimate the office edited, linked or asked to
    /// add is kept if its issues still get that action.</summary>
    private Dictionary<Issue, Action?> Repropose(List<Issue> issues, ActionLookup lookup)
    {
        var before = issues.ToDictionary(i => i, i => i.Action);
        issues.ForEach(i => i.Action = null);
        foreach (var edited in issues.Where(i => before[i] is { Estimate.Edited: true } or { Link: not null } || LastAbout(i) is WorkOrderAsked).Where(i => before[i] is not null).GroupBy(i => before[i]!).ToList())
        {
            Action? kept = null;
            foreach (var issue in edited)
                if (lookup.ActionsFor(issue.Entry!) is [var best, ..] matched && best.Id == edited.Key.Chosen.Id)
                    (issue.Matched, issue.Action) = (matched, kept ??= edited.Key.With(best));
        }
        Propose(issues.Where(i => i.Action is null), lookup);
        return before;
    }

    private static IEnumerable<IGrouping<Action, Issue>> Sharing(IEnumerable<Issue> issues) =>
        issues.Where(i => i.Action is not null).GroupBy(i => i.Action!);

    /// <summary>Gives these issues their own copy of any action they share with the others.</summary>
    private static void Unshare(IEnumerable<Issue> issues, IEnumerable<Issue> others)
    {
        var theirs = others.Select(i => i.Action).ToHashSet();
        foreach (var shared in Sharing(issues).Where(s => theirs.Contains(s.Key)).ToList())
        {
            var copy = shared.Key.Copy();
            foreach (var issue in shared) issue.Action = copy;
        }
    }

    /// <summary>The issue, with every other one its action covers.</summary>
    private IReadOnlyList<Issue> Together(Issue issue) => issue.Action is { } action ? Covered(action) : [issue];

    private void Resolve(IReadOnlyList<Issue> issues, Resolution resolution, Stamp stamp)
    {
        if (issues.Count == 0) return;
        foreach (var issue in issues) (issue.Status, issue.Resolution) = (IssueStatus.Resolved, resolution);
        Raise(new IssueResolved(issues, resolution, stamp));
        ResolvedIfDone(stamp);
    }

    private void ResolvedIfDone(Stamp stamp)
    {
        if (Status == IssueStatus.Resolved) Raise(new FollowUpResolved(Id, stamp));
    }

    private void Raise(DomainEvent happened)
    {
        _raised.Add(happened);
        if (happened is FollowUpEvent mine) _history.Add(mine);
        if (happened is IssueEvent theirs)
            foreach (var issue in theirs.Issues) issue.Add(theirs);

        switch (happened)
        {
            case EstimateApproved e: Start(e.Issues, e.Action); break;
            case ActionStarted e: Start(e.Issues, e.Action); break;
            case IssueHandledInternally e: foreach (var issue in e.Issues) Start([issue], issue.Action); break;
            case LinkedEstimateSent e: foreach (var issue in e.Issues) issue.Status = IssueStatus.WaitingOnCustomer; break;
            case EstimateDenied e: Resolve(e.Issues, Resolution.CustomerHandling, e.Stamp); break;
            case ActionFinished e: Finish(e); break;
        }
    }

    /// <summary>What the customer is asked to approve has a price, can become a work order, and isn't one already as far as the office knows.
    /// One they were sent from the other system is already all that.</summary>
    private void Ready(Action action)
    {
        if (SentThere(action) is not null) return;
        Unless(action.Estimate is not { NeedsPrice: true }, $"Add a price to the estimate for {action.Chosen.Name} first.");
        Unless(!NeedsPicking(action), $"Pick every line of the estimate for {action.Chosen.Name} from the parts and services list first.");
        Unless(PossibleMatches(action).Count == 0, $"Say whether the possible matches are for {action.Chosen.Name} first.");
        if (Covered(action).All(i => i.Status == IssueStatus.ToReview)) NotBeingMade(Covered(action));
    }

    private List<Issue> Covered(Action action)
    {
        var issues = _issues.Where(i => i.Action == action).ToList();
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
        NotBeingMade(issues);
    }
}
