namespace Domain.FollowUps;

/// <summary>How the customer and the office reach each other.</summary>
public enum Way { Text, Email, Call }

/// <summary>One follow-up's texts, emails and calls with its customer, beside the follow-up. What was said stays in the other
/// system: this keeps only when the customer last replied and how far the office has looked, one way at a time, because an
/// email can turn up after a later text.</summary>
public sealed class Conversation(Guid followUpId)
{
    private readonly Dictionary<Way, DateTimeOffset> _heard = [], _seen = [];

    public Guid FollowUpId { get; } = followUpId;

    /// <summary>The customer's latest, each way.</summary>
    public IReadOnlyDictionary<Way, DateTimeOffset> LastHeard => _heard;
    public IReadOnlyDictionary<Way, DateTimeOffset> LastSeen => _seen;

    /// <summary>The customer said something the office hasn't opened.</summary>
    public bool Replied => _heard.Any(h => !_seen.TryGetValue(h.Key, out var seen) || seen < h.Value);

    public void Heard(Way way, DateTimeOffset at) => Forward(_heard, way, at);

    /// <summary>The office was shown everything up to here.</summary>
    public void Seen(Way way, DateTimeOffset at) => Forward(_seen, way, at);

    private static void Forward(Dictionary<Way, DateTimeOffset> times, Way way, DateTimeOffset at)
    {
        if (!times.TryGetValue(way, out var was) || was < at) times[way] = at;
    }
}
