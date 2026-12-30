using Application.FollowUps;
using Domain;
using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;

namespace Application.Tests;

public class NoticeTests
{
    private static readonly IssueType Equipment = new(Guid.NewGuid(), "Equipment");
    private static readonly Subtype Cell = new(Guid.NewGuid(), Equipment.Id, "Salt Cell"), Filter = new(Guid.NewGuid(), Equipment.Id, "Filter");
    private static readonly CatalogIssue Calcium = new(Guid.NewGuid(), Cell.Id, "Calcium Build-up"), Light = new(Guid.NewGuid(), Cell.Id, "Check Cell Light On"),
        Gauge = new(Guid.NewGuid(), Filter.Id, "PSI Gauge Broken"), Odd = new(Guid.NewGuid(), Filter.Id, "Odd Noise");
    private static readonly CatalogAction Clean = new(Guid.NewGuid(), "Salt Cell Clean", Template: new(Guid.NewGuid(), "Clean", [new("Clean", 1, 50, true)])),
        Replace = new(Guid.NewGuid(), "Equipment Replacement"), Visit = new(Guid.NewGuid(), "Return Visit", Tool.CreateQualityControl);
    private static readonly IssueCatalog Catalog = new([Equipment], [Cell, Filter], [Calcium, Light, Gauge, Odd], []);
    private static readonly ActionLookup Lookup = new(new([Clean, Replace, Visit], [new(Calcium.Id, Clean.Id, 1), new(Light.Id, Clean.Id, 1), new(Gauge.Id, Replace.Id, 1), new(Odd.Id, Visit.Id, 1)]));

    private static Notice For(string customer, string? technician, params Line[] replacement)
    {
        var stamp = new Stamp("Alex", new DateTimeOffset(2026, 12, 4, 2, 0, 0, TimeSpan.Zero));   // the evening before, at the office
        var followUp = FollowUp.Submit(new("7", customer), null, technician, false, [.. new[] { Calcium, Light, Gauge, Odd }.Select(i => new ReportedIssue(i, "Private", []))], stamp);
        followUp.ProposeActions(Lookup, stamp);
        if (replacement.Length > 0) followUp.EditEstimate(followUp.Actions.Single(a => a.Chosen == Replace), replacement, stamp);
        return Notice.ToSend(followUp, Catalog);
    }

    [Fact]
    public void An_item_says_the_same_details_once_and_an_issue_without_any_adds_none()
    {
        DetailsTemplate dirty = new(Guid.NewGuid(), "Dirty", [new(Section.WhyItMatters, "It wears the cell")]), dark = new(Guid.NewGuid(), "Dark", [new(Section.HowOften, "Every 3 months")]);
        var catalog = new IssueCatalog(Catalog.Types, Catalog.Subtypes, Catalog.Issues, [dirty, dark]);
        IEnumerable<(string, IReadOnlyList<DetailsSection>)> Of(DetailsTemplate? calcium, DetailsTemplate? light)
        {
            var stamp = new Stamp("Alex", DateTimeOffset.UtcNow);
            var followUp = FollowUp.Submit(new("7", "Pat"), null, "Alex", false, [new(Calcium with { DetailsId = calcium?.Id }, "", []), new(Light with { DetailsId = light?.Id }, "", [])], stamp);
            followUp.ProposeActions(Lookup, stamp);
            return Assert.Single(Notice.ToSend(followUp, catalog).Items).Details!.Select(d => (d.Issues, d.Says));
        }
        Assert.Equal([("Calcium build-up, check cell light on", dirty.Sections)], Of(dirty, dirty));
        Assert.Equal([("Calcium build-up", dirty.Sections), ("Check cell light on", dark.Sections)], Of(dirty, dark));
        Assert.Equal([("Check cell light on", dark.Sections)], Of(null, dark));
        Assert.Empty(Of(null, null));
    }

    [Fact]
    public void One_item_for_each_estimate_with_every_issue_it_fixes()
    {
        var notice = For("SAMPLE, PAT & LEE", "Alex Stone");
        Assert.Equal(("Pat & Lee", "Alex", new DateOnly(2026, 12, 3)), (notice.FirstName, notice.Technician, notice.VisitDate));
        var group = Assert.Single(notice.Groups);
        Assert.Equal(("Equipment", 2), (group.Type, group.Items.Count));
        Assert.Equal(("Salt cell", "Calcium build-up, check cell light on", "Salt cell clean", 50m, true),
            (group.Items[0].Name, group.Items[0].Reported, group.Items[0].NextStep, group.Items[0].Price, group.Items[0].Taxed));
        Assert.Equal(("PSI gauge broken", null), (group.Items[1].Reported, group.Items[1].Price));
    }

    [Fact]
    public void A_replacement_names_the_parts_on_its_estimate()
    {
        var item = For("SAMPLE, PAT", "Alex", new("Pressure gauge", 1, 64.99m, true), new("Labor", 1, 20, false)).Groups[0].Items[1];
        Assert.Equal(("Equipment replacement: Pressure gauge, Labor", 84.99m, true), (item.NextStep, item.Price, item.Taxed));
    }

    [Fact]
    public void A_business_has_no_first_name() => Assert.Null(For("Sample Yacht Club", null).FirstName);
}
