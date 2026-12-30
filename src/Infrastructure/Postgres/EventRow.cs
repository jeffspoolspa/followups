using System.Text.Json;
using System.Text.Json.Serialization;
using Domain;
using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;
using Action = Domain.FollowUps.Action;

namespace Infrastructure.Postgres;

/// <summary>A domain event, saved with what it happened to. The worker starts what follows from it, then marks it handled.</summary>
internal sealed record EventRow(Guid Id, string Kind, DateTimeOffset At, string By, string Data, DateTimeOffset? HandledAt = null)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static EventRow From(DomainEvent happened)
    {
        object data = happened switch
        {
            CatalogChanged e => new { edit = e.Edit.GetType().Name, change = (object)e.Edit },
            FollowUpSplit e => new Facts { FollowUpId = e.FollowUpId, NewFollowUpId = e.NewFollowUpId },
            FollowUpSent e => new Facts { FollowUpId = e.FollowUpId, To = e.To.Email, Phone = e.To.Phone },
            MessageWritten e => new Facts { FollowUpId = e.FollowUpId, MessageId = e.MessageId, Way = e.Way },
            NoteAdded e => new Facts { FollowUpId = e.FollowUpId, Text = e.Text },
            VisitLinked e => new Facts { FollowUpId = e.FollowUpId, Visit = e.Visit },
            FollowUpEvent e => new Facts { FollowUpId = e.FollowUpId },
            IssueChanged e => Of(e) with { Was = e.Was?.Id, Now = e.Now.Id },
            IssueResolved e => Of(e) with { Resolution = e.Resolution },
            ActionStarted e => Of(e) with { Planned = e.Input as QualityControlInput, NewNote = e.Input as TaskNoteInput, Moved = e.Input as RescheduleInput },
            EstimateApproved e => Of(e) with { Outcome = e.Outcome },
            EstimateDenied e => Of(e) with { Outcome = e.Outcome },
            RecordLinked e => Of(e) with { Link = e.Link },
            LinkedEstimateSent e => Of(e) with { Link = e.Link, Sent = e.Sent },
            RecordUnlinked e => Of(e) with { Link = e.Link },
            WorkOrdersFound e => Of(e) with { Records = e.Records },
            MatchesDismissed e => Of(e) with { Records = e.Records },
            WorkOrderRefused e => Of(e) with { Text = e.Why },
            ActionFinished e => Of(e) with { Cancelled = e.Cancelled },
            IssueEvent e => Of(e),
            _ => throw new ArgumentOutOfRangeException(nameof(happened), $"{happened.GetType().Name} can't be saved."),
        };
        return new(happened.Id, happened.GetType().Name, happened.Stamp.At.ToUniversalTime(), happened.Stamp.By, JsonSerializer.Serialize(data, Json));
    }

    private static Facts Of(IssueEvent e) => new() { IssueIds = [.. e.Issues.Select(i => i.Id)], ActionId = ActionIn(e)?.Id };

    public static Action? ActionIn(DomainEvent happened) => happened switch
    {
        ActionProposed e => e.Action,
        EstimateEdited e => e.Action,
        EstimateApproved e => e.Action,
        EstimateDenied e => e.Action,
        ActionStarted e => e.Action,
        RecordLinked e => e.Action,
        LinkedEstimateSent e => e.Action,
        RecordUnlinked e => e.Action,
        WorkOrdersFound e => e.Action,
        MatchesDismissed e => e.Action,
        WorkOrderAsked e => e.Action,
        WorkOrderRefused e => e.Action,
        ActionFinished e => e.Action,
        _ => null,
    };

    /// <summary>The follow-ups or issues whose history it is in.</summary>
    public static IEnumerable<Guid> Subjects(DomainEvent happened) => happened switch
    {
        FollowUpSplit e => [e.FollowUpId, e.NewFollowUpId],
        FollowUpEvent e => [e.FollowUpId],
        IssueEvent e => e.Issues.Select(i => i.Id),
        _ => [],
    };

    public Facts Read() => JsonSerializer.Deserialize<Facts>(Data, Json)!;

    /// <param name="on">The issues it happened to that are on the follow-up being read. After a split the others are elsewhere.</param>
    public DomainEvent Event(Facts facts, IReadOnlyList<Issue> on, IReadOnlyDictionary<Guid, Action> actions, IReadOnlyDictionary<Guid, CatalogIssue> entries)
    {
        var stamp = new Stamp(By, At);
        Action Action() => actions[facts.ActionId!.Value];
        DomainEvent happened = Kind switch
        {
            nameof(FollowUpSubmitted) => new FollowUpSubmitted(facts.FollowUpId!.Value, stamp),
            nameof(FollowUpSplit) => new FollowUpSplit(facts.FollowUpId!.Value, facts.NewFollowUpId!.Value, stamp),
            nameof(FollowUpSent) => new FollowUpSent(facts.FollowUpId!.Value, new(facts.To, facts.Phone), stamp),
            nameof(MessageWritten) => new MessageWritten(facts.FollowUpId!.Value, facts.MessageId!.Value, facts.Way!.Value, stamp),
            nameof(NoteAdded) => new NoteAdded(facts.FollowUpId!.Value, facts.Text!, stamp),
            nameof(VisitLinked) => new VisitLinked(facts.FollowUpId!.Value, facts.Visit!, stamp),
            nameof(FollowUpResolved) => new FollowUpResolved(facts.FollowUpId!.Value, stamp),
            nameof(ActionProposed) => new ActionProposed(on, Action(), stamp),
            nameof(EstimateEdited) => new EstimateEdited(on, Action(), stamp),
            nameof(IssueChanged) => new IssueChanged(on, facts.Was is { } was ? entries[was] : null, entries[facts.Now!.Value], stamp),
            nameof(EstimateApproved) => new EstimateApproved(on, Action(), facts.Outcome!, stamp),
            nameof(EstimateDenied) => new EstimateDenied(on, Action(), facts.Outcome!, stamp),
            nameof(ActionStarted) => new ActionStarted(on, Action(), (ToolInput?)facts.Planned ?? (ToolInput?)facts.NewNote ?? facts.Moved!, stamp),
            nameof(RecordLinked) => new RecordLinked(on, Action(), facts.Link!, stamp),
            nameof(LinkedEstimateSent) => new LinkedEstimateSent(on, Action(), facts.Link!, facts.Sent!.Value, stamp),
            nameof(RecordUnlinked) => new RecordUnlinked(on, Action(), facts.Link!, stamp),
            nameof(WorkOrdersFound) => new WorkOrdersFound(on, Action(), facts.Records!, stamp),
            nameof(MatchesDismissed) => new MatchesDismissed(on, Action(), facts.Records!, stamp),
            nameof(WorkOrderAsked) => new WorkOrderAsked(on, Action(), stamp),
            nameof(WorkOrderRefused) => new WorkOrderRefused(on, Action(), facts.Text!, stamp),
            nameof(ActionFinished) => new ActionFinished(on, Action(), facts.Cancelled!.Value, stamp),
            nameof(IssueResolved) => new IssueResolved(on, facts.Resolution!.Value, stamp),
            nameof(IssueHandledInternally) => new IssueHandledInternally(on, stamp),
            nameof(IssueReopened) => new IssueReopened(on, stamp),
            _ => throw new InvalidOperationException($"{Kind} isn't in a follow-up's history."),
        };
        return happened with { Id = Id };
    }

    /// <summary>What an event says beyond who and when. Ids stand for what it happened to.</summary>
    public sealed record Facts
    {
        public Guid? FollowUpId { get; init; }
        public Guid? NewFollowUpId { get; init; }
        /// <summary>The email address a follow-up went to.</summary>
        public string? To { get; init; }
        public string? Phone { get; init; }
        public string? Text { get; init; }
        public Guid? MessageId { get; init; }
        public Way? Way { get; init; }
        public Visit? Visit { get; init; }
        /// <summary>What an action was started with: one of these three, by its tool.</summary>
        public QualityControlInput? Planned { get; init; }
        public TaskNoteInput? NewNote { get; init; }
        public RescheduleInput? Moved { get; init; }
        public IReadOnlyList<Guid>? IssueIds { get; init; }
        public Guid? ActionId { get; init; }
        public Guid? Was { get; init; }
        public Guid? Now { get; init; }
        public LinkedRecord? Link { get; init; }
        public DateOnly? Sent { get; init; }
        public IReadOnlyList<LinkedRecord>? Records { get; init; }
        public Outcome? Outcome { get; init; }
        public bool? Cancelled { get; init; }
        public Resolution? Resolution { get; init; }
    }
}
