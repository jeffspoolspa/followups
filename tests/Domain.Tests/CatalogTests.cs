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
    public void A_details_template_has_each_section_once_with_text_and_stays_while_an_issue_uses_it()
    {
        DetailsSection why = new(Section.WhyItMatters, " It wears the cell \n"), often = new(Section.HowOften, "Every 3 months");
        var details = new DetailsTemplate(Guid.NewGuid(), "Clean", [often, why]);
        Refused(new SaveIssue(Light with { DetailsId = details.Id }));
        Refused(new SaveDetails(details with { Sections = [] }));
        Refused(new SaveDetails(details with { Sections = [why, why] }));
        Refused(new SaveDetails(details with { Sections = [why, new(Section.HowOften, " \n")] }));

        Book.Edit(new SaveDetails(details), Office);
        Book.Edit(new SaveIssue(Light with { DetailsId = details.Id }), Office);
        Assert.Equal(["Every 3 months", "It wears the cell"], Book.Issues.DetailsOf(Book.Issues.Issue(Light.Id))!.Sections.Select(s => s.Text));
        Assert.Null(Book.Issues.DetailsOf(Calcium));
        Refused(new SaveDetails(details with { Retired = true }));
        Book.Edit(new SaveIssue(Light), Office);
        Book.Edit(new SaveDetails(details with { Retired = true }), Office);
        Refused(new SaveIssue(Light with { DetailsId = details.Id }));
    }

    [Fact]
    public void A_details_photo_is_a_jpeg_and_not_too_large()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0];
        Assert.Equal(jpeg, new DetailsPhoto(Guid.NewGuid(), jpeg).Jpeg);
        Assert.Throws<RuleBroken>(() => new DetailsPhoto(Guid.NewGuid(), [.. "<svg/>"u8]));
        Assert.Throws<RuleBroken>(() => new DetailsPhoto(Guid.NewGuid(), [.. jpeg, .. new byte[DetailsPhoto.Largest]]));
    }

    [Fact]
    public void An_issue_stays_in_the_subtype_it_was_added_to()
    {
        Refused(new SaveIssue(Light with { SubtypeId = Pump.Id }));
        Book.Edit(new SaveIssue(Light with { Name = "Cell light on" }), Office);
        Assert.Equal(SaltCell.Id, Book.Issues.Issue(Light.Id).SubtypeId);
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

    public static TheoryData<IReadOnlyList<Line>> Wrong => new()
    {
        Array.Empty<Line>(),
        new Line[] { new(" ", 1, 50, false, Listed) },
        new Line[] { new("Clean", 0, 50, false, Listed) },
        new Line[] { new("Clean", 1, -5, false, Listed) },
        new Line[] { new("Clean", 1, 50.005m, false, Listed) },
    };

    [Theory, MemberData(nameof(Wrong), DisableDiscoveryEnumeration = true)]
    public void A_template_without_lines_that_can_be_charged_is_refused(IReadOnlyList<Line> lines) => Refused(new SaveTemplate(CleanLines with { Lines = lines }));

    [Fact]
    public void Every_line_of_a_template_is_picked_from_the_list()
    {
        EstimateTemplate typed = CleanLines with { Lines = [.. CleanLines.Lines, new("Acid", 1, 5, true)] };
        Refused(new SaveTemplate(typed));
        Book.Edit(new SaveAction(Clean with { Template = null }), Office);
        Book.Edit(new SaveTemplate(typed with { Retired = true }), Office);   // one from before can still be retired
    }

    [Fact]
    public void An_action_starts_from_a_template_in_the_catalog_or_from_none()
    {
        Refused(new SaveAction(Return with { Template = CleanLines }));
        Refused(new SaveAction(Clean with { Template = CleanLines with { Id = Guid.NewGuid() } }));
        Book.Edit(new SaveAction(Clean with { Template = null }), Office);
        Book.Edit(new SaveTemplate(CleanLines with { Retired = true }), Office);
        Refused(new SaveAction(Clean with { Template = Book.Templates[0] }));
        Refused(new SaveTemplate(CleanLines with { Id = Guid.NewGuid(), Name = "diagnosis" }));
    }

    [Fact]
    public void Changing_a_template_changes_every_action_that_starts_from_it()
    {
        var dearer = CleanLines with { Lines = [new("Clean", 1, 60, false, Listed)] };
        Book.Edit(new SaveTemplate(dearer), Office);
        Assert.Equal(dearer, _make.Lookup.ActionsFor(Calcium)[0].Template);
        Refused(new SaveTemplate(dearer with { Retired = true }));
    }
}
