using Domain.FollowUps;

namespace Application.Ports;

/// <summary>Where conversations are kept. Beside the follow-up, so a reply never makes a page someone has open out of date.</summary>
public interface IConversations
{
    /// <summary>One for each of these, empty for those nobody has replied to.</summary>
    Task<IReadOnlyDictionary<Guid, Conversation>> Of(IReadOnlyCollection<Guid> followUpIds, CancellationToken cancel);

    /// <summary>Times only ever go forward, so a check and an open page can save at once.</summary>
    Task Save(Conversation conversation, CancellationToken cancel);
}
