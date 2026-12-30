using Application;
using Application.FollowUps;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Workers;

/// <summary>Starts what follows from each saved event: right after a save, and again every half minute for whatever didn't work.
/// Nothing tells us when the other system sends an estimate or a customer replies, so those are looked up every few minutes.</summary>
public sealed class EventWorker(StartsOn starts, CheckSentEstimates sent, CheckReplies replies, ILogger<EventWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        var next = DateTimeOffset.MinValue;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            await RunNow(stopping);
            await Try(() => starts.Check(null, stopping));
            if (DateTimeOffset.UtcNow < next) continue;
            next = DateTimeOffset.UtcNow.AddMinutes(5);
            await Try(() => sent.Run(stopping));
            await Try(() => replies.Run(stopping));
        }
        while (await timer.WaitForNextTickAsync(stopping));
    }

    /// <summary>After a save, so the page comes back with what followed. A failure is logged, because the save itself stands.</summary>
    /// <param name="shown">The follow-up the page shows next, whose estimates are checked before it does.</param>
    public async Task RunNow(CancellationToken cancel, Guid? shown = null)
    {
        await Try(() => starts.Run(cancel));
        if (shown is not null) await Try(() => starts.Check(shown, cancel));
    }

    private async Task Try(Func<Task> what)
    {
        try { await what(); }
        catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "An event couldn't be handled. It is tried again in half a minute."); }
    }
}
