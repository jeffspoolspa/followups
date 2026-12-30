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

    /// <summary>Turns an estimate the customer approved into work to schedule. The customer is never emailed about it. Throws if it isn't known to be done yet, and repeating it is then safe.</summary>
    Task<Accepted> Accept(Guid key, LinkedRecord estimate, CancellationToken cancel);
}

/// <param name="Total">What it comes to there, before tax. Null if it was refused.</param>
/// <param name="Refused">Why the other system wouldn't change it, or what it got wrong. Null once it is done.</param>
public sealed record Accepted(decimal? Total, string? Refused);

/// <param name="Stage">An estimate, or work to schedule.</param>
/// <param name="About">What to write on it.</param>
public sealed record NewWorkOrder(Customer Customer, WorkStage Stage, DateOnly Date, string About, Estimate Estimate);

/// <summary>The one it made, or why the other system refused it.</summary>
public sealed record Made(LinkedRecord? Record, string? Refused);
