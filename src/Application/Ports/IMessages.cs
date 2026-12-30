using Application.FollowUps;
using Domain.FollowUps;

namespace Application.Ports;

/// <summary>What this app says by email.</summary>
public interface IMessages
{
    /// <summary>Why nothing can go to this address yet, or empty when it can. Asked before a follow-up is sent, because sending can't be undone.</summary>
    string? WhyNot(string to);

    /// <summary>The notice, with the customer's link. Throws if it isn't known to have gone, and repeating it is then safe.</summary>
    /// <param name="key">The same for every try, so the customer never gets a second email.</param>
    /// <returns>False when the address was refused, so trying again won't help.</returns>
    Task<bool> SendNotice(Guid key, string to, Notice notice, string linkKey, CancellationToken cancel);

    /// <summary>Tells the office that a customer's email didn't go.</summary>
    Task TellOfficeNotSent(Guid key, Customer customer, string to, CancellationToken cancel);
}
