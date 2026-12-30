using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Application.FollowUps;
using Application.Ports;
using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;
using Acl.Comms;
using Infrastructure.Workers;
using Presentation.Customers;
using Presentation.SignIn;

namespace Presentation.Office;

/// <summary>What the follow-ups page in web/ reads and changes.</summary>
internal static class FollowUpApi
{
    private const int MostResolved = 200;

    /// <summary>Shown where the link goes in a text.</summary>
    private const string NoLinkYet = "[their link]";

    public static void MapFollowUpApi(this WebApplication app)
    {
        app.MapGet("/api/follow-ups", async (bool? resolved, IFollowUps followUps, IConversations conversations, ICatalogs catalogs, CancellationToken cancel) =>
        {
            var issues = (await catalogs.Get(cancel)).Issues;
            var found = resolved == true ? await followUps.Resolved(MostResolved, cancel) : await followUps.Open(cancel);
            var talks = await conversations.Of([.. found.Select(f => f.Id)], cancel);
            return found.Select(f => Shown(f, issues, f.Status != IssueStatus.Resolved && talks[f.Id].Replied));
        });

        app.MapGet("/api/follow-ups/{id:guid}/conversation", async (Guid id, ReadConversation read, CancellationToken cancel) =>
        {
            var talk = await read.Run(id, cancel);
            return new
            {
                Messages = talk.Said.Select(m => new { m.Id, Way = $"{m.Way}", m.At, m.FromCustomer, m.Text, m.Subject, Went = m.Went?.ToString(), Call = m.Call is { } c ? new { How = $"{c.How}", c.Seconds } : null }),
                Unread = talk.Unread.Select(w => $"{w}"), talk.Cut,
                UpTo = talk.Said.Where(m => m.FromCustomer).GroupBy(m => m.Way).ToDictionary(g => $"{g.Key}", g => g.Max(m => m.At)),
            };
        }).AddEndpointFilter(Refusals.Say);

        app.MapPost("/api/follow-ups/{id:guid}/conversation/seen", async (Guid id, Dictionary<Way, DateTimeOffset> upTo, SeeReplies see, CancellationToken cancel) =>
        {
            await see.Run(id, upTo, cancel);
            return new { id };
        }).AddEndpointFilter(Refusals.Say);

        app.MapPost("/api/follow-ups/{id:guid}/messages", async (Guid id, Writing writing, WriteMessage write, TimeProvider clock, ClaimsPrincipal person, CancellationToken cancel) =>
        {
            await write.Run(id, writing.Id, writing.ByEmail ? Way.Email : Way.Text, writing.Text, new Stamp(person.Email(), clock.GetUtcNow()), cancel);
            return new { id };
        }).AddEndpointFilter(Refusals.Say);

        app.MapGet("/api/follow-ups/{id:guid}/preview", async (Guid id, PreviewFollowUp preview, CancellationToken cancel) =>
        {
            var (notice, to) = await preview.Run(id, cancel);
            return new { Email = NoticeEmail.For(notice, "#"), Text = NoticeText.For(notice, NoLinkYet), Page = CustomerApi.Shown(notice), To = to.Email, to.Phone };   // there is no link until it is sent
        }).AddEndpointFilter(Refusals.Say);

        app.MapGet("/api/follow-ups/{id:guid}/visits", async (Guid id, FindVisits find, CancellationToken cancel) =>
            (await find.Run(id, cancel)).Select(f => new { f.Visit.Link.Id, f.Visit.Date, f.Visit.Technician, f.Work })).AddEndpointFilter(Refusals.Say);

        app.MapGet("/api/follow-ups/{id:guid}/visit-log", (Guid id, Guid? actionId, ViewVisitLog view, CancellationToken cancel) => view.Run(id, actionId, cancel)).AddEndpointFilter(Refusals.Say);

        app.MapGet("/api/follow-ups/{id:guid}/actions/{actionId:guid}/work-orders", async (Guid id, Guid actionId, FindWorkOrders find, CancellationToken cancel) =>
            (await find.Run(id, actionId, cancel)).Select(c => new { c.Order.Link.Id, c.Order.Date, Stage = c.Order.Stage.ToString(), c.Order.Work, c.Order.About, c.Order.Total, c.Order.Sent, Lines = c.Order.Lines.Select(l => l.Item), c.Possible })).AddEndpointFilter(Refusals.Say);

        app.MapGet("/api/follow-ups/{id:guid}/tasks", async (Guid id, FindTasks find, CancellationToken cancel) =>
            (await find.Run(id, cancel)).Select(t => new { t.Link.Id, t.Work, t.Repeats, t.Technician, t.Note })).AddEndpointFilter(Refusals.Say);

        app.MapGet("/api/follow-ups/{id:guid}/visits-to-move", async (Guid id, FindVisitsToMove find, CancellationToken cancel) =>
            (await find.Run(id, cancel)).Select(f => new { f.Visit.Link.Id, f.Visit.Date, f.Visit.Technician, f.Work })).AddEndpointFilter(Refusals.Say);

        app.MapGet("/api/technicians", async (StartAction start, CancellationToken cancel) =>
            (await start.Technicians(cancel)).Select(t => new { t.Link.Id, t.Name })).AddEndpointFilter(Refusals.Say);

        app.MapPost("/api/follow-ups", async (New added, SubmitFollowUp submit, EventWorker worker, TimeProvider clock, ClaimsPrincipal person, CancellationToken cancel) =>
        {
            var submission = new Submission(new Customer(added.CustomerId.Trim(), added.CustomerName.Trim()), null, null, added.EquipmentOff,
                [.. added.Issues.Select(i => new Found(i.CatalogIssueId, i.Note.Trim(), []))]);
            var id = await submit.Run(submission, new Stamp(person.Email(), clock.GetUtcNow()), cancel);
            await worker.RunNow(cancel, id);
            return new { id };
        }).AddEndpointFilter(Refusals.Say);

        app.MapPost("/api/follow-ups/{id:guid}", async (Guid id, Changed changed, IServiceProvider services, EventWorker worker, TimeProvider clock, ClaimsPrincipal person, CancellationToken cancel) =>
        {
            var shown = await changed.Change.Run(services, new Opened(id, changed.Version), new Stamp(person.Email(), clock.GetUtcNow()), cancel);
            await worker.RunNow(cancel, shown);
            return new { id = shown };
        }).AddEndpointFilter(Refusals.Say);
    }

    public sealed record New(string CustomerId, string CustomerName, bool EquipmentOff, IReadOnlyList<NewIssue> Issues);
    public sealed record NewIssue(Guid CatalogIssueId, string Note);

    /// <param name="Id">Made by the page for each message, and kept when it is tried again.</param>
    public sealed record Writing(Guid Id, bool ByEmail, string Text);

    public sealed record Changed(int Version, Change Change);

    /// <summary>One thing the office did on the page. Each runs one workflow, and gives back the follow-up to show next.</summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
    [JsonDerivedType(typeof(Correct), "correct")]
    [JsonDerivedType(typeof(Add), "add")]
    [JsonDerivedType(typeof(Dismiss), "dismiss")]
    [JsonDerivedType(typeof(Skip), "skip")]
    [JsonDerivedType(typeof(Internal), "internal")]
    [JsonDerivedType(typeof(Done), "done")]
    [JsonDerivedType(typeof(Started), "start")]
    [JsonDerivedType(typeof(TaskNote), "tasknote")]
    [JsonDerivedType(typeof(Move), "move")]
    [JsonDerivedType(typeof(Reopen), "reopen")]
    [JsonDerivedType(typeof(Estimate), "estimate")]
    [JsonDerivedType(typeof(Split), "split")]
    [JsonDerivedType(typeof(Note), "note")]
    [JsonDerivedType(typeof(Link), "visit")]
    [JsonDerivedType(typeof(Send), "send")]
    [JsonDerivedType(typeof(Phoned), "phoned")]
    [JsonDerivedType(typeof(Order), "order")]
    [JsonDerivedType(typeof(NoMatch), "nomatch")]
    [JsonDerivedType(typeof(Unlink), "unlink")]
    [JsonDerivedType(typeof(AddOrder), "addorder")]
    public abstract record Change
    {
        public abstract Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel);
    }

    public sealed record Correct(Guid IssueId, Guid CatalogIssueId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<ReviewFollowUp>().Correct(opened, IssueId, CatalogIssueId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    /// <summary>For an issue that isn't in the catalog yet. Linking it to one that is there is <see cref="Correct"/>.</summary>
    public sealed record Add(Guid IssueId, NewEntry Made) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<AddIssueToCatalog>().Run(opened, IssueId, Made, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Dismiss(Guid IssueId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<ReviewFollowUp>().Dismiss(opened, IssueId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Skip(IReadOnlyList<Guid> IssueIds) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<ReviewFollowUp>().Skip(opened, IssueIds, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Internal(IReadOnlyList<Guid> IssueIds) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<ReviewFollowUp>().HandleInternally(opened, IssueIds, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Done(Guid IssueId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<ReviewFollowUp>().MarkDone(opened, IssueId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    /// <summary>Sends someone on a quality control visit.</summary>
    public sealed record Started(Guid ActionId, DateOnly Date, string TechnicianId, string Check) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<StartAction>().QualityControl(opened, ActionId, Date, TechnicianId, Check, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    /// <summary>Replaces the whole note on one of the customer's tasks.</summary>
    public sealed record TaskNote(Guid ActionId, string TaskId, string Was, string Note) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<StartAction>().TaskNote(opened, ActionId, TaskId, Was, Note, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Move(Guid ActionId, string VisitId, DateOnly Date, string TechnicianId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<StartAction>().Reschedule(opened, ActionId, VisitId, Date, TechnicianId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Reopen(Guid IssueId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<ReviewFollowUp>().Reopen(opened, IssueId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Estimate(Guid ActionId, IReadOnlyList<Line> Lines) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<EditEstimate>().Run(opened, ActionId, [.. Lines.Select(l => l with { Item = l.Item.Trim() })], stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Split(IReadOnlyList<Guid> IssueIds) : Change
    {
        public override Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel) =>
            services.GetRequiredService<SplitFollowUp>().Run(opened, IssueIds, stamp, cancel);
    }

    public sealed record Note(string Text) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<AddNote>().Run(opened, Text, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Link(string VisitId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<LinkVisit>().Run(opened, VisitId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Send(string? To, string? Phone) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<SendToCustomer>().Run(opened, new(To, Phone), stamp, cancel);
            return opened.FollowUpId;
        }
    }

    /// <summary>What the customer said on the phone.</summary>
    public sealed record Phoned(Guid ActionId, bool Approved) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<RecordOutcome>().ByPhone(opened, ActionId, Approved ? Answer.Approved : Answer.Denied, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    /// <summary>The estimate or work order the office picked.</summary>
    public sealed record Order(Guid ActionId, string OrderId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<LinkWorkOrder>().Run(opened, ActionId, OrderId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record NoMatch(Guid ActionId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<LinkWorkOrder>().NoneMatch(opened, ActionId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record Unlink(Guid ActionId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<LinkWorkOrder>().Unlink(opened, ActionId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    public sealed record AddOrder(Guid ActionId) : Change
    {
        public override async Task<Guid> Run(IServiceProvider services, Opened opened, Stamp stamp, CancellationToken cancel)
        {
            await services.GetRequiredService<LinkWorkOrder>().AskToAdd(opened, ActionId, stamp, cancel);
            return opened.FollowUpId;
        }
    }

    private static object Shown(FollowUp f, IssueCatalog catalog, bool replied) => new
    {
        f.Id, f.Version, f.Customer, Visit = f.Visit is { } v ? new { v.Link.Id, v.Date, v.Technician } : null, f.Technician, f.EquipmentOff, Status = f.Status.ToString(),
        SentTo = f.SentTo is { } to ? new { to.Email, to.Phone } : null, Replied = replied,
        SubmittedAt = f.Timeline[0].Stamp.At,
        Issues = f.Issues.Select(i => new
        {
            i.Id, CatalogIssueId = i.Entry?.Id, i.Name, Within = Within(i, catalog), i.Other?.TypeId, i.Other?.SubtypeId, i.Note, Photos = i.Photos.Select(p => p.Key),
            Status = i.Status.ToString(), Resolution = i.Resolution?.ToString(), ActionId = i.Action?.Id, i.NeedsLink, i.NeedsMatch, i.CanReopen, i.Internal, i.Visited,
        }),
        Actions = f.Actions.Select(a => new { a.Id, a.Chosen.Name, Tool = a.Chosen.Tool.ToString(), a.Estimate?.Lines, a.Estimate?.Total, SentThere = f.SentThere(a),
            NeedsPrice = a.Estimate?.NeedsPrice == true && f.SentThere(a) is null, NeedsPicking = FollowUp.NeedsPicking(a),
            Outcome = a.Estimate?.Outcome is { } o ? new { Approved = o.Answer == Answer.Approved, o.At, o.By, ByPhone = o.How == Channel.Phone } : null,
            Order = a.Link?.Id, Possible = f.PossibleMatches(a).Count, CanUnlink = f.CanUnlink(a), BeingMade = f.BeingMade(a), NotMade = f.WhyNotMade(a),
            Started = Input(f.StartOf(a.Id)?.Input) }),
        ReadOut = Notice.Handling(1),   // the office reads this to a customer who declines
        Notes = f.Timeline.OfType<NoteAdded>().Reverse().Select(e => new { e.Id, e.Stamp.At, e.Stamp.By, e.Text }),
        Timeline = f.Timeline.Where(e => e is not NoteAdded).Select(e => new { e.Id, e.Stamp.At, e.Stamp.By, Said = Said(e, f),
            LogOf = e is RecordLinked { Action: { Chosen.Tool: Tool.CreateQualityControl or Tool.RescheduleVisit } visited } ? visited.Id : (Guid?)null }),
    };

    private static object? Input(ToolInput? input) => input switch
    {
        QualityControlInput i => new { i.Date, Technician = i.Technician.Name, i.Check },
        RescheduleInput i => new { i.Date, Technician = i.Technician.Name, From = new { i.Visit.Date, i.Visit.Technician } },
        TaskNoteInput i => new { i.Was, i.Note },
        _ => null,
    };

    /// <summary>The subtype an issue is in. For Other, as much of its place as the technician picked.</summary>
    private static string? Within(Issue issue, IssueCatalog catalog) =>
        (issue.Entry?.SubtypeId ?? issue.Other?.SubtypeId) is { } subtype ? catalog.Subtypes.Single(s => s.Id == subtype).Name
        : issue.Other?.TypeId is { } type ? catalog.Types.Single(t => t.Id == type).Name : null;

    /// <summary>An event in the office's words.</summary>
    private static string Said(DomainEvent happened, FollowUp on)
    {
        static string Day(DateOnly date) => date.ToString("MMM d", CultureInfo.InvariantCulture);
        static string Text(string note) => note.Length > 0 ? $"“{note}”" : "none";
        static string Names(IssueEvent e) => string.Join(" and ", e.Issues.Select(i => i.Name));
        return happened switch
        {
            FollowUpSubmitted => "Submitted",
            FollowUpSplit e => e.FollowUpId == on.Id ? "Split issues into their own follow-up" : "Split off from another follow-up",
            FollowUpSent e => $"Sent to {e.To}",
            MessageWritten e => e.Way == Way.Text ? "Texted the customer" : "Emailed the customer",
            VisitLinked e => $"Linked the visit on {Day(e.Visit.Date)} by {e.Visit.Technician}",
            FollowUpResolved => "Every issue resolved",
            ActionProposed e => $"Proposed {e.Action.Chosen.Name} for {Names(e)}",
            EstimateEdited e => $"Edited the estimate for {e.Action.Chosen.Name}",
            IssueChanged { Was: null } e => $"Linked {e.Issues[0].Other?.Label} to {e.Now.Name}",
            IssueChanged e => $"Changed {e.Was!.Name} to {e.Now.Name}",
            EstimateApproved e => $"Approved {e.Action.Chosen.Name}",
            EstimateDenied e => $"Declined {e.Action.Chosen.Name}",
            ActionStarted { Input: QualityControlInput i } e => $"Started {e.Action.Chosen.Name} for {Day(i.Date)} by {i.Technician.Name}",
            ActionStarted { Input: RescheduleInput i } e => $"Started {e.Action.Chosen.Name}: from {Day(i.Visit.Date)} by {i.Visit.Technician} to {Day(i.Date)} by {i.Technician.Name}",
            ActionStarted { Input: TaskNoteInput i } e => $"Started {e.Action.Chosen.Name}. New note: {Text(i.Note)}. Old note: {Text(i.Was)}",
            WorkOrdersFound { Records: [] } => "What may have matched is no longer in ION",
            WorkOrdersFound e => $"Found {e.Records.Count} possible {(e.Records.Count == 1 ? "match" : "matches")} in ION for {e.Action.Chosen.Name}",
            MatchesDismissed e => $"None of those found in ION is for {e.Action.Chosen.Name}",
            WorkOrderAsked e => $"Asked to add the estimate for {e.Action.Chosen.Name} to ION",
            WorkOrderRefused e => $"{e.Action.Chosen.Name} didn't go into ION: {e.Why}",
            RecordLinked e => $"Linked ION {e.Link.Kind} {e.Link.Id} to {e.Action.Chosen.Name}",
            LinkedEstimateSent e => $"ION sent the customer estimate {e.Link.Id} on {Day(e.Sent)}",
            RecordUnlinked e => $"Unlinked ION {e.Link.Kind} {e.Link.Id} from {e.Action.Chosen.Name}",
            ActionFinished e => e.Cancelled ? $"{e.Action.Chosen.Name} was cancelled" : $"Finished {e.Action.Chosen.Name}",
            IssueResolved { Resolution: Resolution.NotAnIssue } e => $"Marked {Names(e)} as not an issue",
            IssueResolved { Resolution: Resolution.NoActionNeeded } e => $"{Names(e)} needs no action",
            IssueResolved { Resolution: Resolution.CustomerHandling } e => $"Customer is handling {Names(e)}",
            IssueResolved { Resolution: Resolution.Skipped } e => $"Skipped {Names(e)}",
            IssueHandledInternally e => $"Handling {Names(e)} internally",
            IssueResolved e => $"Resolved {Names(e)}",
            IssueReopened e => $"Reopened {Names(e)}",
            _ => happened.GetType().Name,
        };
    }
}
