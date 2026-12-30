using System.Globalization;
using Application.Ports;
using Domain.Catalogs;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Shows the office what the customer would be sent. Changes nothing.</summary>
public sealed class PreviewFollowUp(IFollowUps followUps, ICatalogs catalogs)
{
    public async Task<Notice> Run(Guid followUpId, CancellationToken cancel = default) =>
        Notice.For(await followUps.Get(followUpId, cancel), (await catalogs.Get(cancel)).Issues);
}

/// <summary>What the customer reads, in the email and on the page its link opens. Both are made from this, so they always agree.
/// It never holds the technician's or the office's notes.</summary>
/// <param name="FirstName">Empty for a business, or any name not written as LAST, FIRST.</param>
public sealed record Notice(string AccountId, string? FirstName, DateOnly VisitDate, string? Technician, IReadOnlyList<Notice.Group> Groups)
{
    /// <summary>The items of one type.</summary>
    public sealed record Group(string Type, IReadOnlyList<Item> Items);

    /// <summary>One estimate to answer, with every issue it fixes.</summary>
    /// <param name="Price">Before tax. Empty while the office still has to price it.</param>
    /// <param name="Taxed">Tax is added to some of it.</param>
    public sealed record Item(Guid ActionId, string Name, string Reported, string NextStep, decimal? Price, bool Taxed);

    private static readonly TimeZoneInfo OfficeTime = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    public static Notice For(FollowUp followUp, IssueCatalog catalog)
    {
        var subtypes = catalog.Subtypes.ToDictionary(s => s.Id);
        var types = catalog.Types.ToDictionary(t => t.Id, t => t.Name);
        var groups =
            from issue in followUp.Issues
            where issue is { Status: IssueStatus.ToReview, Action.Estimate: not null }
            group issue by issue.Action into fixedBy
            let first = subtypes[fixedBy.First().Entry.SubtypeId]
            group Shown(fixedBy.Key, [.. fixedBy], subtypes) by types[first.TypeId] into type
            select new Group(Sentence(type.Key), [.. type]);

        var submitted = TimeZoneInfo.ConvertTime(followUp.Timeline[0].Stamp.At, OfficeTime);
        return new(followUp.Customer.Id, FirstNameIn(followUp.Customer.Name), followUp.Visit?.Date ?? DateOnly.FromDateTime(submitted.DateTime),
            followUp.Technician?.Split(' ')[0], [.. groups]);
    }

    private static Item Shown(Domain.FollowUps.Action action, IReadOnlyList<Issue> issues, Dictionary<Guid, Subtype> subtypes)
    {
        var estimate = action.Estimate!;
        return new(action.Id, Sentence(string.Join(", ", issues.Select(i => subtypes[i.Entry.SubtypeId].Name).Distinct())),
            Sentence(string.Join(", ", issues.Select(i => i.Entry.Name))), NextStep(action.Chosen, estimate),
            estimate.NeedsPrice ? null : estimate.Total, estimate.Lines.Any(l => l.Taxed));
    }

    /// <summary>An action without a template, such as an equipment replacement, only says what it is in the estimate's lines.</summary>
    private static string NextStep(CatalogAction action, Estimate estimate) => action.Template is null && !estimate.IsBlank
        ? $"{Sentence(action.Name)}: {string.Join(", ", estimate.Lines.Select(l => l.Item))}" : Sentence(action.Name);

    /// <summary>Catalog names are in title case, and a customer reads sentences. Short words in capitals, such as PSI, stay.</summary>
    private static string Sentence(string name) =>
        string.Join(' ', name.Split(' ').Select((word, at) => word.Length > 1 && word.All(char.IsUpper) ? word
            : at == 0 ? word : word.ToLowerInvariant()));

    /// <summary>ION writes a person as LAST, FIRST.</summary>
    private static string? FirstNameIn(string name) =>
        name.Split(',', 2, StringSplitOptions.TrimEntries) is [_, { Length: > 0 } first]
            ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(first.ToLowerInvariant()) : null;
}
