using Domain.Catalogs;

namespace Domain.FollowUps;

/// <summary>An estimate or a work order as the other system has it now. Shown, never saved: only its link is kept.</summary>
/// <param name="Work">What kind of job it is, such as estimate or delivery.</param>
/// <param name="About">What was written on it.</param>
/// <param name="Total">Before tax.</param>
public sealed record ListedWorkOrder(LinkedRecord Link, DateOnly Date, WorkStage Stage, string Work, string About, IReadOnlyList<Line> Lines, decimal Total);

/// <summary>An estimate there is a work order nobody has agreed to yet.</summary>
public enum WorkStage { Estimate, Scheduled, Done }
