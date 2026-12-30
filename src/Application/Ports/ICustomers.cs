using Domain.FollowUps;

namespace Application.Ports;

/// <summary>Customers, in the system that has them.</summary>
public interface ICustomers
{
    /// <summary>The email address on file, if there is one. Throws <see cref="CantLookUp"/> if it can't be asked.</summary>
    Task<string?> EmailOf(Customer customer, CancellationToken cancel);
}
