using System.Globalization;
using Application.Ports;
using Domain.Catalogs;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Shows the office what the customer would be sent, and the address and phone number on file for them. Changes nothing.</summary>
public sealed class PreviewFollowUp(IFollowUps followUps, ICatalogs catalogs, ICustomers customers)
{
    public async Task<(Notice Notice, SendTo To)> Run(Guid followUpId, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        return (Notice.ToSend(followUp, (await catalogs.Get(cancel)).Issues), await OnFile(followUp.Customer, cancel));
    }

    /// <summary>Without it the preview still opens, and the office types where it goes.</summary>
    private async Task<SendTo> OnFile(Customer customer, CancellationToken cancel)
    {
        try { return await customers.ContactOf(customer, cancel); }
        catch (CantLookUp) { return new(null); }
    }
}

/// <summary>What the customer reads, in the email or text and on the page its link opens. All are made from this, so they always agree. Only the page shows the prices.
/// It never holds the technician's or the office's notes.</summary>
/// <param name="FirstName">Empty for a business, or any name not written as LAST, FIRST.</param>
public sealed record Notice(string AccountId, string? FirstName, DateOnly VisitDate, string? Technician, IReadOnlyList<Notice.Group> Groups)
{
    /// <summary>The items of one type.</summary>
    public sealed record Group(string Type, IReadOnlyList<Item> Items);

    /// <summary>What the catalog says about one or more of the issues.</summary>
    public sealed record Detail(string Issues, IReadOnlyList<DetailsSection> Says);

    /// <summary>One estimate to answer, with every issue it fixes.</summary>
    /// <param name="Price">Before tax. Empty while the office still has to price it.</param>
    /// <param name="Taxed">Tax is added to some of it.</param>
    /// <param name="Answer">The customer's, once they have given it.</param>
    /// <param name="Details">Only on the page, for whoever wants to read more.</param>
    public sealed record Item(Guid ActionId, string Name, string Reported, string NextStep, decimal? Price, bool Taxed, Answer? Answer, IReadOnlyList<Detail>? Details = null)
    {
        /// <summary>As the customer reads it, kept with their answer.</summary>
        public string Words => $"{Name}. Reported: {Reported}. Recommended: {NextStep}, {PriceWords}.";
        public string? PriceWords => Price is { } price ? price.ToString("$#,0.00", CultureInfo.InvariantCulture) + (Taxed ? " plus tax" : "") : null;
    }

    public IEnumerable<Item> Items => Groups.SelectMany(g => g.Items);

    /// <summary>What the customer agrees to for the items they decline. One confirmation covers them all.</summary>
    public static string Handling(int items) => $"You are responsible for handling {(items > 1 ? "these items" : "this item")}. Maintenance may be paused if equipment is not "
        + "working, or if our technicians do not have all the materials they need on site to perform service.";

    /// <summary>What would go out now.</summary>
    public static Notice ToSend(FollowUp followUp, IssueCatalog catalog) => For(followUp, catalog, i => i.Status == IssueStatus.ToReview);

    /// <summary>What we sent and has no answer yet. An estimate sent from the other system isn't on our page.</summary>
    public static Notice ToAnswer(FollowUp followUp, IssueCatalog catalog) => For(followUp, catalog, i => i.Status == IssueStatus.WaitingOnCustomer && Ours(followUp, i));

    /// <summary>All that we sent, answered or not. What the office handles itself was never theirs to answer.</summary>
    public static Notice Sent(FollowUp followUp, IssueCatalog catalog) => For(followUp, catalog, i => i.Status != IssueStatus.ToReview && !i.Internal && Ours(followUp, i));

    private static bool Ours(FollowUp followUp, Issue issue) => followUp.SentThere(issue.Action!) is null;

    public static Notice Whole(FollowUp followUp, IssueCatalog catalog) => For(followUp, catalog, _ => true);

    private static Notice For(FollowUp followUp, IssueCatalog catalog, Func<Issue, bool> which)
    {
        var subtypes = catalog.Subtypes.ToDictionary(s => s.Id);
        var types = catalog.Types.ToDictionary(t => t.Id, t => t.Name);
        var groups =
            from issue in followUp.Issues
            where issue.Action?.Estimate is not null && which(issue)
            group issue by issue.Action! into fixedBy
            let first = subtypes[fixedBy.First().Entry!.SubtypeId]
            group Shown(fixedBy.Key, [.. fixedBy], subtypes, catalog) by types[first.TypeId] into type
            select new Group(Sentence(type.Key), [.. type]);

        return new(followUp.Customer.Id, FirstNameIn(followUp.Customer.Name), followUp.Visit?.Date ?? followUp.ReportedOn,
            followUp.Technician?.Split(' ')[0], [.. groups]);
    }

    private static Item Shown(Domain.FollowUps.Action action, IReadOnlyList<Issue> issues, Dictionary<Guid, Subtype> subtypes, IssueCatalog catalog)
    {
        var estimate = action.Estimate!;
        return new(action.Id, Sentence(string.Join(", ", issues.Select(i => subtypes[i.Entry!.SubtypeId].Name).Distinct())),
            Sentence(string.Join(", ", issues.Select(i => i.Name))), NextStep(action.Chosen, estimate),
            estimate.NeedsPrice ? null : estimate.Total, estimate.Lines.Any(l => l.Taxed), estimate.Outcome?.Answer,
            [.. issues.GroupBy(i => catalog.DetailsOf(i.Entry!)?.Id).Where(g => g.Key is not null)
                .Select(g => new Detail(Sentence(string.Join(", ", g.Select(i => i.Name).Distinct())), catalog.DetailsOf(g.First().Entry!)!.Sections))]);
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
