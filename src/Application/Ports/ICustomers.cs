using Domain.FollowUps;

namespace Application.Ports;

/// <summary>Customers, in the system that has them.</summary>
public interface ICustomers
{
    /// <summary>The email address and phone number on file, each empty if there is none. Throws <see cref="CantLookUp"/> if it can't be asked.</summary>
    Task<SendTo> ContactOf(Customer customer, CancellationToken cancel);
}
