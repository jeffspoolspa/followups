namespace Domain.Events;

/// <summary>Who did something, and when.</summary>
public sealed record Stamp(string By, DateTimeOffset At);

/// <summary>What just happened. Saved with what it happened to, and other workflows can start from it.</summary>
public abstract record DomainEvent(Stamp Stamp)
{
    /// <summary>In the order they happened.</summary>
    public Guid Id { get; init; } = EventId.Next();
}
