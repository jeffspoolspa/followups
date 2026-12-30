using Application.FollowUps;
using Domain.FollowUps;

namespace Application.Ports;

/// <summary>What this app says by email and by text.</summary>
public interface IMessages
{
    /// <summary>Why nothing can go there yet, or empty when it can. Asked before a follow-up is sent, because sending can't be undone.</summary>
    string? WhyNot(SendTo to);

    /// <summary>The notice as an email, with the customer's link. Throws if it isn't known to have gone, and repeating it is then safe.</summary>
    /// <param name="key">The same for every try, so the customer never gets a second one. The email and the text of one follow-up can share it.</param>
    Task<Delivery> EmailNotice(Guid key, string email, Notice notice, string linkKey, CancellationToken cancel);

    /// <summary>The same notice as a text.</summary>
    Task<Delivery> TextNotice(Guid key, string phone, Notice notice, string linkKey, CancellationToken cancel);

    /// <summary>Tells the office that a customer may have got nothing.</summary>
    Task TellOfficeNotSent(Guid key, Customer customer, SendTo to, CancellationToken cancel);
}

/// <summary>How one message ended. Trying again changes none of these.</summary>
public enum Delivery
{
    Taken,

    /// <summary>It didn't go: a bad address, or a customer who asked for no more texts.</summary>
    Refused,

    /// <summary>It may have gone. It isn't repeated, because the customer could get it twice.</summary>
    Unsure,
}
