using Application.Ports;

namespace Application.FollowUps;

/// <summary>Shows the customer's current tasks with their notes, so the office can say whose note to change. Saves nothing.</summary>
public sealed class FindTasks(IFollowUps followUps, ITasks tasks)
{
    public async Task<IReadOnlyList<ListedTask>> Run(Guid followUpId, CancellationToken cancel = default) =>
        await tasks.Find((await followUps.Get(followUpId, cancel)).Customer, cancel);
}
