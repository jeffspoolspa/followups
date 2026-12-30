using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The office turns an issue that came in as Other into a real one: adds it to the catalog, with its type and subtype if
/// they are new, and links the issue to it. ProposeActions then starts from IssueChanged.</summary>
public sealed class AddIssueToCatalog(IFollowUps followUps, ICatalogs catalogs)
{
    /// <remarks>Two saves. If the second is lost, the row is in the catalog and the office links to it as an existing one.</remarks>
    public async Task Run(Opened opened, Guid issueId, NewEntry added, Stamp stamp, CancellationToken cancel = default)
    {
        var followUp = await opened.Get(followUps, cancel);
        var issue = followUp.Issue(issueId);
        var book = await catalogs.Get(cancel);
        var (entry, edits) = added.Rows();
        CatalogChanged[] happened = [.. edits.Select(edit => book.Edit(edit, stamp))];
        followUp.CorrectIssue(issue, entry, stamp);   // refused before anything is saved

        await catalogs.Save(book, happened, cancel);
        await followUps.Save([followUp], cancel);
    }
}

/// <summary>An issue for the catalog, in a type and subtype that are there already or are new too.</summary>
public sealed record NewEntry(NewPart Type, NewPart Subtype, string Issue)
{
    internal (CatalogIssue Entry, IReadOnlyList<CatalogEdit> Edits) Rows()
    {
        if (Type.Id is null && Subtype.Id is not null) throw new RuleBroken("A new type starts with a new subtype.");
        var type = new IssueType(Type.Id ?? Guid.CreateVersion7(), Type.Name.Trim());
        var subtype = new Subtype(Subtype.Id ?? Guid.CreateVersion7(), type.Id, Subtype.Name.Trim());
        var entry = new CatalogIssue(Guid.CreateVersion7(), subtype.Id, Issue.Trim());
        List<CatalogEdit> edits = [];
        if (Type.Id is null) edits.Add(new SaveType(type));
        if (Subtype.Id is null) edits.Add(new SaveSubtype(subtype));
        return (entry, [.. edits, new SaveIssue(entry)]);
    }
}

/// <param name="Id">Empty when it is new.</param>
/// <param name="Name">Only read when it is new.</param>
public sealed record NewPart(Guid? Id, string Name);
