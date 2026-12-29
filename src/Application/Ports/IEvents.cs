namespace Application.Ports;

/// <summary>The saved events that a workflow still has to start from.</summary>
public interface IEvents
{
    /// <summary>In the order they happened.</summary>
    Task<IReadOnlyList<Waiting>> Waiting(IReadOnlyCollection<string> kinds, CancellationToken cancel);
    Task Handled(IReadOnlyCollection<Guid> events, CancellationToken cancel);
}

/// <param name="Kind">The event's name, such as FollowUpSubmitted.</param>
/// <param name="FollowUpId">Whose it is. Empty for a catalog's.</param>
public sealed record Waiting(Guid Id, string Kind, Guid? FollowUpId);
