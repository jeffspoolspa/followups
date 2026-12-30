using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;

namespace Domain.Tests;

/// <summary>A small catalog, and follow-ups made from it.</summary>
internal sealed class Make
{
    public static readonly LinkedRecord Listed = new("ION", "item", "7");
    public static readonly Stamp Office = new("office", new DateTimeOffset(2026, 12, 29, 15, 0, 0, TimeSpan.Zero));

    public static readonly QualityControlInput Tomorrow = new(new(2026, 12, 30), new(new("ION", "user", "9"), "Alex"), "Look");

    public static readonly IssueType Equipment = new(Guid.NewGuid(), "Equipment");
    public static readonly Subtype SaltCell = new(Guid.NewGuid(), Equipment.Id, "Salt cell"), Pump = new(Guid.NewGuid(), Equipment.Id, "Pump");
    public static readonly CatalogIssue
        Calcium = new(Guid.NewGuid(), SaltCell.Id, "Calcium build-up"),
        Light = new(Guid.NewGuid(), SaltCell.Id, "Check cell light on"),
        Dead = new(Guid.NewGuid(), SaltCell.Id, "Not producing"),
        Basket = new(Guid.NewGuid(), Pump.Id, "Broken basket"),
        Noisy = new(Guid.NewGuid(), Pump.Id, "Noisy", NeedsAction: false),
        Unmatched = new(Guid.NewGuid(), Pump.Id, "Leaking");
    public static readonly EstimateTemplate
        CleanLines = new(Guid.NewGuid(), "Salt cell clean", [new("Clean", 1, 50, false, Listed)]),
        Diagnosis = new(Guid.NewGuid(), "Diagnosis", [new("Diagnosis", 1, 95, false, Listed)]);
    public static readonly CatalogAction
        Clean = new(Guid.NewGuid(), "Salt cell clean", Template: CleanLines),
        Replace = new(Guid.NewGuid(), "Replace the cell"),
        NewBasket = new(Guid.NewGuid(), "Replace the pump basket"),
        Diagnose = new(Guid.NewGuid(), "Diagnose", Template: Diagnosis),
        Return = new(Guid.NewGuid(), "Return visit", Tool.CreateQualityControl),
        ChangeNote = new(Guid.NewGuid(), "Change the task note", Tool.UpdateTaskNotes),
        Reschedule = new(Guid.NewGuid(), "Reschedule the visit", Tool.RescheduleVisit);

    public CatalogBook Book { get; } = new(
        new IssueCatalog([Equipment], [SaltCell, Pump], [Calcium, Light, Dead, Basket, Noisy, Unmatched], []),
        new ActionCatalog([Clean, Replace, NewBasket, Diagnose, Return, ChangeNote, Reschedule],
        [
            new(Calcium.Id, Clean.Id, 1), new(Calcium.Id, Replace.Id, 2), new(Light.Id, Replace.Id, 2), new(Light.Id, Clean.Id, 1),
            new(Dead.Id, Diagnose.Id, 1), new(Basket.Id, NewBasket.Id, 1),
        ]), [CleanLines, Diagnosis], 1);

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
        followUp.Send(new("pat@example.com"), "key", Office);
        followUp.TakeRaised();
        return followUp;
    }

    public static FollowUp Submitted(params CatalogIssue[] issues) => Domain.FollowUps.FollowUp.Submit(
        new Customer("1", "Pat"), null, "Alex", false, [.. issues.Select(i => new ReportedIssue(i, "", []))], Office);

    public static Outcome Says(Answer answer, Channel how = Channel.Link) => new(answer, "Pat", Office.At, how, "Salt cell clean, $50");
}
