using Domain;
using Domain.FollowUps;

namespace Application.Ports;

/// <summary>Estimates and work orders in the system that has them. Nothing Find returns is saved but the link someone confirms.</summary>
public interface IWorkOrders
{
    /// <summary>This customer's, dated since this day. Not the cancelled ones, or estimates that are closed. Throws <see cref="CantLookUp"/> if that system doesn't answer.</summary>
    Task<IReadOnlyList<ListedWorkOrder>> Find(Customer customer, DateOnly since, CancellationToken cancel);

    /// <summary>Makes one. The customer is never emailed about it. Throws if it isn't known to be there yet, and repeating it is then safe.</summary>
    /// <param name="key">The same for every try, so it is never made twice.</param>
    Task<Made> Make(Guid key, NewWorkOrder order, CancellationToken cancel);
}

/// <param name="Stage">An estimate, or work to schedule.</param>
/// <param name="About">What to write on it.</param>
public sealed record NewWorkOrder(Customer Customer, WorkStage Stage, DateOnly Date, string About, Estimate Estimate);

/// <summary>The one it made, or why the other system refused it.</summary>
public sealed record Made(LinkedRecord? Record, string? Refused);
