using Domain.FollowUps;

namespace Application.Ports;

/// <summary>Texts, emails and calls with one customer, read live from the system that has them all.</summary>
public interface ITalk
{
    /// <summary>What passed between us since then, oldest first, except what other apps sent. Emails are only those in this follow-up's own threads.
    /// A way that can't be read is named, and the rest still comes.</summary>
    /// <param name="ours">What this follow-up sent.</param>
    Task<Talk> Read(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel);

    /// <summary>The customer's latest this way, or null if there is none. An email outside this follow-up's own threads isn't one. Throws when
    /// it can't be asked.</summary>
    /// <param name="ours">What this follow-up sent.</param>
    Task<Reply?> LastReply(SendTo with, Way way, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel);

    /// <summary>The email a new one goes under: the customer's latest, or else the one this follow-up went out as. Null when there is
    /// neither. Throws when it can't be asked.</summary>
    /// <param name="ours">What this follow-up sent.</param>
    Task<Reply?> EmailToAnswer(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel);

    /// <summary>Sends one text or email. Throws <see cref="NotSentYet"/> when it didn't get through, and repeating it is then safe.</summary>
    /// <param name="id">The same for every try, so the customer never gets it twice.</param>
    /// <param name="answers">The email it answers, so it lands in the same thread.</param>
    Task<Delivery> Write(Guid id, Way way, string to, string text, Reply? answers, CancellationToken cancel);
}

/// <param name="Unread">What can't be read right now.</param>
/// <param name="Cut">There is more than is given here, all of it older.</param>
public sealed record Talk(IReadOnlyList<Message> Said, IReadOnlyList<Way> Unread, bool Cut = false);

/// <summary>One text, email or call.</summary>
/// <param name="Text">What was said, or the summary of a call that has one.</param>
/// <param name="Went">How sending it ended. Null for a call and for what the customer sent.</param>
/// <param name="Call">Only for a call.</param>
/// <param name="Html">Only for the email the follow-up went out as, to show it as the customer got it. Nobody else's is trusted to be shown.</param>
public sealed record Message(string Id, Way Way, DateTimeOffset At, bool FromCustomer, string? Text, string? Subject, Delivery? Went, CallEnded? Call = null, string? Html = null);

public enum CallEnd { Answered, Missed, Voicemail }
public sealed record CallEnded(CallEnd How, int? Seconds);

public sealed record Reply(string Id, DateTimeOffset At, string? Subject);

public sealed class NotSentYet(Exception? why = null) : Exception("This couldn't be sent right now. Try again: it won't go twice.", why);
