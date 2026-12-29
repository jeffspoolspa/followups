using Domain.Catalogs;
using static Domain.Tests.Make;

namespace Domain.Tests;

public class CatalogTests
{
    private readonly Make _make = new();
    private CatalogBook Book => _make.Book;

    private void Refused(CatalogEdit edit) => Assert.Throws<RuleBroken>(() => Book.Edit(edit, Office));

    [Fact]
    public void The_lookup_gives_an_issues_actions_best_first_without_retired_ones()
    {
        Assert.Equal([Clean, Replace], _make.Lookup.ActionsFor(Light));
        Book.Edit(new SaveAction(Clean with { Retired = true }), Office);
        Assert.Equal([Replace], _make.Lookup.ActionsFor(Light));
        Assert.Empty(_make.Lookup.ActionsFor(Unmatched));
    }

    [Fact]
    public void Matches_are_ranked_in_the_order_given()
    {
        Book.Edit(new SetMatches(Light.Id, [Replace.Id, Clean.Id]), Office);
        Assert.Equal([Replace, Clean], _make.Lookup.ActionsFor(Light));
        Assert.Equal([Clean, Replace], _make.Lookup.ActionsFor(Calcium));
    }

    [Fact]
    public void Matches_need_an_issue_that_needs_an_action_and_each_action_once()
    {
        Refused(new SetMatches(Noisy.Id, [Clean.Id]));
        Refused(new SetMatches(Light.Id, [Clean.Id, Clean.Id]));
        Refused(new SetMatches(Light.Id, [Guid.NewGuid()]));
        Refused(new SetMatches(Guid.NewGuid(), [Clean.Id]));
        Refused(new SaveIssue(Light with { NeedsAction = false }));
    }

    [Fact]
    public void Technicians_can_pick_only_what_is_in_use_at_every_level()
    {
        Book.Edit(new SaveIssue(Light with { Retired = true }), Office);
        Assert.DoesNotContain(Light.Id, Book.Issues.Choices.Select(i => i.Id));
        Book.Edit(new SaveSubtype(SaltCell with { Retired = true }), Office);
        Assert.Equal([Basket, Noisy, Unmatched], Book.Issues.Choices);
        Book.Edit(new SaveType(Equipment with { Retired = true }), Office);
        Assert.Empty(Book.Issues.Choices);
    }

    [Fact]
    public void Names_are_needed_and_not_used_twice_side_by_side()
    {
        Refused(new SaveType(new(Guid.NewGuid(), " ")));
        Refused(new SaveType(new(Guid.NewGuid(), "equipment")));
        Refused(new SaveIssue(new(Guid.NewGuid(), SaltCell.Id, "Not producing")));
        Book.Edit(new SaveIssue(new(Guid.NewGuid(), Pump.Id, "Not producing")), Office);
        Refused(new SaveSubtype(new(Guid.NewGuid(), Guid.NewGuid(), "Heater")));
    }

    public static TheoryData<CatalogAction> Wrong => new()
    {
        Clean with { Lines = [] },
        Clean with { Lines = [new("Clean", 1, 0)] },
        Clean with { Lines = [new("Clean", 0, 50)] },
        Clean with { Lines = [new("Clean", 1, -5), new("Cell", 1, 50)] },
        Clean with { Lines = [new("Clean", 1, 50.005m)] },
        Clean with { ApprovedBy = Approver.Office },
        Clean with { Procedure = new BookReturnVisit() },
        Estimate with { Lines = [new("Basket", 1, 35)] },
        Estimate with { ApprovedBy = Approver.Office },
        Return with { Lines = [new("Visit", 1, 10)] },
    };

    [Theory, MemberData(nameof(Wrong), DisableDiscoveryEnumeration = true)]
    public void An_action_whose_price_and_approver_dont_fit_is_refused(CatalogAction action) => Refused(new SaveAction(action));

    [Fact]
    public void A_template_needs_lines_and_its_own_name()
    {
        var basket = new EstimateTemplate(Guid.NewGuid(), "Pump basket", [new("SPX1600M", 1, 34.99m)]);
        Assert.Equal(basket, Book.Save(basket, Office).Template);
        Assert.Throws<RuleBroken>(() => Book.Save(basket with { Id = Guid.NewGuid() }, Office));
        Assert.Throws<RuleBroken>(() => Book.Save(basket with { Lines = [] }, Office));
    }
}
