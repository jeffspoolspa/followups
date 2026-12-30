using Application.FollowUps;
using Application.Ports;
using Domain.Events;

namespace Application;

/// <summary>Which workflow each event starts. An event is marked handled only once its workflow has run, so nothing is lost if
/// the app stops partway: every workflow here can safely run twice.</summary>
public sealed class StartsOn(IEvents events, ProposeActions propose, RefreshProposedActions refresh, EmailNotice email, ScheduleQualityVisit schedule) : IDisposable
{
    /// <summary>Who the history names for what the app does itself.</summary>
    public const string By = "Catalog";

    private static readonly string[] Kinds = [nameof(FollowUpSubmitted), nameof(IssueChanged), nameof(CatalogChanged), nameof(FollowUpSent), nameof(QualityVisitAsked)];
    private readonly SemaphoreSlim _one = new(1);

    /// <summary>Starts everything that is waiting. One that fails stays waiting and doesn't hold up the rest.</summary>
    public async Task Run(CancellationToken cancel = default)
    {
        await _one.WaitAsync(cancel);
        try
        {
            List<Exception> failed = [];
            // One refresh covers every catalog change so far, and one proposal every event on the same follow-up. Each send is its own email, and each visit asked for its own
            foreach (var same in (await events.Waiting(Kinds, cancel)).GroupBy(e => e.Kind is nameof(FollowUpSent) or nameof(QualityVisitAsked) ? e.Id : e.FollowUpId).ToList())
            {
                try
                {
                    if (same.First() is { Kind: nameof(FollowUpSent), FollowUpId: { } sentId } sent) await email.Run(sentId, sent.Id, cancel);
                    else if (same.First() is { Kind: nameof(QualityVisitAsked), FollowUpId: { } visitedId } asked) await schedule.Run(visitedId, asked.Id, cancel);
                    else if (same.Key is { } followUpId) await propose.Run(followUpId, cancel);
                    else await refresh.Run(cancel);
                    await events.Handled([.. same.Select(e => e.Id)], cancel);
                }
                catch (Exception e) when (e is not OperationCanceledException) { failed.Add(e); }
            }
            if (failed.Count > 0) throw new AggregateException(failed);
        }
        finally { _one.Release(); }
    }

    public void Dispose() => _one.Dispose();
}
