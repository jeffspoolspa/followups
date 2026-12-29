using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;

namespace Domain.Tests;

/// <summary>A small catalog, and follow-ups made from it.</summary>
internal sealed class Make
{
    public static readonly Stamp Office = new("office", new DateTimeOffset(2026, 12, 29, 15, 0, 0, TimeSpan.Zero));

    public static readonly IssueType Equipment = new(Guid.NewGuid(), "Equipment");
    public static readonly Subtype SaltCell = new(Guid.NewGuid(), Equipment.Id, "Salt cell"), Pump = new(Guid.NewGuid(), Equipment.Id, "Pump");
    public static readonly CatalogIssue
        Calcium = new(Guid.NewGuid(), SaltCell.Id, "Calcium build-up"),
        Light = new(Guid.NewGuid(), SaltCell.Id, "Check cell light on"),
        Dead = new(Guid.NewGuid(), SaltCell.Id, "Not producing"),
        Basket = new(Guid.NewGuid(), Pump.Id, "Broken basket"),
        Noisy = new(Guid.NewGuid(), Pump.Id, "Noisy", NeedsAction: false),
        Unmatched = new(Guid.NewGuid(), Pump.Id, "Leaking");
    public static readonly CatalogAction
        Clean = new(Guid.NewGuid(), "Salt cell clean", Pricing.Fixed, [new("Clean", 1, 50)], Approver.Customer, new CreateWorkOrder(false)),
        Replace = new(Guid.NewGuid(), "Replace the cell", Pricing.Fixed, [new("Cell", 1, 900)], Approver.Customer, new CreateWorkOrder(false)),
        Estimate = new(Guid.NewGuid(), "Estimate", Pricing.Estimate, [], Approver.Customer, new CreateWorkOrder(false)),
        Diagnose = new(Guid.NewGuid(), "Diagnose", Pricing.Fixed, [new("Diagnosis", 1, 95)], Approver.Customer, new CreateWorkOrder(true), WhenDone.BackToReview),
        Return = new(Guid.NewGuid(), "Return visit", Pricing.Free, [], Approver.Office, new BookReturnVisit());

    public CatalogBook Book { get; } = new(
        new IssueCatalog([Equipment], [SaltCell, Pump], [Calcium, Light, Dead, Basket, Noisy, Unmatched]),
        new ActionCatalog([Clean, Replace, Estimate, Diagnose, Return],
        [
            new(Calcium.Id, Clean.Id, 1), new(Calcium.Id, Replace.Id, 2), new(Light.Id, Replace.Id, 2), new(Light.Id, Clean.Id, 1),
            new(Dead.Id, Diagnose.Id, 1), new(Basket.Id, Estimate.Id, 1),
        ]), [], 1);

    public ActionLookup Lookup => new(Book.Actions);

    /// <summary>Submitted, with actions proposed and what was raised so far taken.</summary>
    public FollowUp FollowUp(params CatalogIssue[] issues)
    {
        var followUp = Submitted(issues);
        followUp.ProposeActions(Lookup, Office);
        followUp.TakeRaised();
        return followUp;
    }

    public FollowUp Sent(params CatalogIssue[] issues)
    {
        var followUp = FollowUp(issues);
        followUp.Send("pat@example.com", Office);
        followUp.TakeRaised();
        return followUp;
    }

    public static FollowUp Submitted(params CatalogIssue[] issues) => Domain.FollowUps.FollowUp.Submit(
        new Customer("1", "Pat"), new Visit("9", new DateOnly(2026, 12, 28)), "Alex", false, [.. issues.Select(i => new ReportedIssue(i, "", []))], Office);

    public static Outcome Says(Answer answer, Channel how = Channel.Link) => new(answer, "Pat", Office.At, how, "Salt cell clean, $50");
}
