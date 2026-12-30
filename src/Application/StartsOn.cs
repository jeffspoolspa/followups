using Application.FollowUps;
using Application.Ports;
using Domain.Events;

namespace Application;

/// <summary>Which workflow each event starts. An event is marked handled only once its workflow has run, so nothing is lost if
/// the app stops partway: every workflow here can safely run twice.</summary>
public sealed class StartsOn(IEvents events, ProposeActions propose, RefreshProposedActions refresh, EmailNotice email, ScheduleQualityVisit schedule,
    CarryOutActions carryOut, CheckWorkOrders check) : IDisposable
{
    /// <summary>Who the history names for what the app does itself.</summary>
    public const string By = "Catalog";

    /// <summary>Each of these is its own email, visit or work order. One proposal covers every other event on the same follow-up, and one refresh every catalog change so far.</summary>
    private static readonly string[] Own = [nameof(FollowUpSent), nameof(QualityVisitAsked), nameof(WorkOrderAsked), nameof(EstimateApproved)];
    private static readonly string[] Kinds = [nameof(FollowUpSubmitted), nameof(IssueChanged), nameof(CatalogChanged), .. Own];
    private static readonly string[] Checked = [nameof(ActionProposed), nameof(EstimateEdited)];
    private readonly SemaphoreSlim _one = new(1);

    /// <summary>Starts everything that is waiting but the checks. One that fails stays waiting and doesn't hold up the rest.</summary>
    public async Task Run(CancellationToken cancel = default)
    {
        await _one.WaitAsync(cancel);
        try
        {
            await Each((await events.Waiting(Kinds, cancel)).GroupBy(e => Own.Contains(e.Kind) ? e.Id : e.FollowUpId), Start, cancel);
        }
        finally { _one.Release(); }
    }

    /// <summary>Looks for what may already cover the estimates that changed. Apart from the rest, because one catalog change can mean many lookups.</summary>
    /// <param name="only">The follow-up someone is waiting for, or null for all of them.</param>
    public async Task Check(Guid? only, CancellationToken cancel = default) =>
        await Each((await events.Waiting(Checked, cancel)).Where(e => only is null || e.FollowUpId == only).GroupBy(e => e.FollowUpId),
            (same, stop) => check.Run(same.FollowUpId!.Value, stop), cancel);

    private Task Start(Waiting first, CancellationToken cancel) => first switch
    {
        { Kind: nameof(FollowUpSent), FollowUpId: { } id } => email.Run(id, first.Id, cancel),
        { Kind: nameof(QualityVisitAsked), FollowUpId: { } id } => schedule.Run(id, first.Id, cancel),
        { Kind: nameof(WorkOrderAsked) or nameof(EstimateApproved), FollowUpId: { } id } => carryOut.Run(id, first.Id, cancel),
        { FollowUpId: { } id } => propose.Run(id, cancel),
        _ => refresh.Run(cancel),
    };

    private async Task Each(IEnumerable<IGrouping<Guid?, Waiting>> waiting, Func<Waiting, CancellationToken, Task> start, CancellationToken cancel)
    {
        List<Exception> failed = [];
        foreach (var same in waiting.ToList())
        {
            try
            {
                await start(same.First(), cancel);
                await events.Handled([.. same.Select(e => e.Id)], cancel);
            }
            catch (Exception e) when (e is not OperationCanceledException) { failed.Add(e); }
        }
        if (failed.Count > 0) throw new AggregateException(failed);
    }

    public void Dispose() => _one.Dispose();
}
