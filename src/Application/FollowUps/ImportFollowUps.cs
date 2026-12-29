using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Submits follow-ups from another system, dated when they were reported. All of them are saved, or none.
/// Each brings its own id, so running a file twice adds nothing. ProposeActions starts from them as from any other.</summary>
public sealed class ImportFollowUps(IFollowUps followUps, ICatalogs catalogs)
{
    /// <returns>How many were added.</returns>
    public async Task<int> Run(IReadOnlyList<Imported> imported, CancellationToken cancel = default)
    {
        var catalog = (await catalogs.Get(cancel)).Issues;
        var known = await followUps.Known([.. imported.Select(i => i.Id)], cancel);
        // Oldest first, so the list reads in the order they were reported
        List<FollowUp> added = [.. imported.Where(i => !known.Contains(i.Id)).OrderBy(i => i.ReportedAt).Select(i => Submitted(i, catalog))];
        if (added.Count > 0) await followUps.Save(added, cancel);
        return added.Count;
    }

    private static FollowUp Submitted(Imported i, IssueCatalog catalog)
    {
        var followUp = FollowUp.Submit(i.Customer, null, i.Technician, i.EquipmentOff,
            [.. i.Issues.Select(n => new ReportedIssue(Entry(catalog, n), n.Note, []))], new Stamp(i.Technician ?? "Airtable", i.ReportedAt), i.Id);
        foreach (var note in i.Notes ?? []) followUp.AddNote(note.Text, new Stamp(note.By, note.At));
        return followUp;
    }

    private static CatalogIssue Entry(IssueCatalog catalog, Imported.Issue named)
    {
        var types = catalog.Types.ToDictionary(t => t.Id, t => t.Name);
        var subtypes = catalog.Subtypes.Where(s => Same(s.Name, named.Subtype) && Same(types[s.TypeId], named.Type)).Select(s => s.Id).ToHashSet();
        return catalog.Choices.FirstOrDefault(i => subtypes.Contains(i.SubtypeId) && Same(i.Name, named.Name))
            ?? throw new RuleBroken($"{named.Type}, {named.Subtype}, {named.Name} isn't in the catalog.");
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

public sealed record Imported(Guid Id, Customer Customer, string? Technician, DateTimeOffset ReportedAt, bool EquipmentOff, IReadOnlyList<Imported.Issue> Issues,
    IReadOnlyList<Imported.OfficeNote>? Notes = null)
{
    public sealed record Issue(string Type, string Subtype, string Name, string Note);
    public sealed record OfficeNote(string By, DateTimeOffset At, string Text);
}
