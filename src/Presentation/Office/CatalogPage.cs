using System.Security.Claims;
using System.Text.Json.Serialization;
using Application.Catalogs;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.Events;
using Presentation.SignIn;

namespace Presentation.Office;

/// <summary>Where the office edits the catalogs. It shows what is in use, and sends what one press of Save changed.</summary>
internal static class CatalogPage
{
    public static void MapCatalogPage(this WebApplication app)
    {
        app.MapGet("/", () => Results.Redirect("/catalog"));
        app.MapGet("/catalog", (IWebHostEnvironment host) => Results.File(host.WebRootFileProvider.GetFileInfo("catalog.html").PhysicalPath!, "text/html"));

        app.MapGet("/api/catalog", async (ICatalogs catalogs, CancellationToken cancel) => Shown.From(await catalogs.Get(cancel)));

        app.MapPost("/api/catalog", async (Saved saved, ICatalogs catalogs, EditCatalog edit, TimeProvider clock, ClaimsPrincipal person, CancellationToken cancel) =>
        {
            try
            {
                var book = await catalogs.Get(cancel);
                CatalogMoved.Check(book, saved.Version);
                await edit.Run([.. saved.Edits.Select(e => e.In(book))], saved.Version, new Stamp(person.Email(), clock.GetUtcNow()), cancel);
                return Results.Ok(Shown.From(await catalogs.Get(cancel)));
            }
            catch (RuleBroken broken)
            {
                return Results.Json(new { problem = broken.Message }, statusCode: StatusCodes.Status422UnprocessableEntity);
            }
            catch (CatalogMoved moved)
            {
                return Results.Json(new { problem = moved.Message }, statusCode: StatusCodes.Status409Conflict);
            }
        });
    }

    public sealed record Saved(int Version, IReadOnlyList<Change> Edits);

    /// <summary>One changed row as the page sends it: ids where the domain holds the thing itself.</summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
    [JsonDerivedType(typeof(TypeRow), "type")]
    [JsonDerivedType(typeof(SubtypeRow), "subtype")]
    [JsonDerivedType(typeof(IssueRow), "issue")]
    [JsonDerivedType(typeof(ActionRow), "action")]
    [JsonDerivedType(typeof(TemplateRow), "template")]
    [JsonDerivedType(typeof(MatchesRow), "matches")]
    public abstract record Change
    {
        public abstract CatalogEdit In(CatalogBook book);
    }

    public sealed record TypeRow(Guid Id, string Name) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SaveType(new(Id, Name.Trim()));
    }

    public sealed record SubtypeRow(Guid Id, Guid TypeId, string Name, bool Retired = false) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SaveSubtype(new(Id, TypeId, Name.Trim(), Retired));
    }

    public sealed record IssueRow(Guid Id, Guid SubtypeId, string Name, bool NeedsAction = true, bool Retired = false) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SaveIssue(new(Id, SubtypeId, Name.Trim(), NeedsAction, Retired));
    }

    public sealed record ActionRow(Guid Id, string Name, bool NeedsEstimate, Guid? TemplateId, bool Retired = false) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SaveAction(new(Id, Name.Trim(), NeedsEstimate,
            TemplateId is null ? null : book.Templates.FirstOrDefault(t => t.Id == TemplateId) ?? throw new RuleBroken("That template isn't in the catalog."), Retired));
    }

    public sealed record TemplateRow(Guid Id, string Name, IReadOnlyList<Line> Lines, bool Retired = false) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SaveTemplate(new(Id, Name.Trim(), [.. Lines.Select(l => l with { Item = l.Item.Trim() })], Retired));
    }

    public sealed record MatchesRow(Guid IssueId, IReadOnlyList<Guid> ActionIds) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SetMatches(IssueId, ActionIds);
    }

    /// <summary>What the page shows. Retired rows stay in the database and off the page.</summary>
    public sealed record Shown(int Version, IEnumerable<object> Types, IEnumerable<object> Subtypes, IEnumerable<object> Issues,
        IEnumerable<object> Actions, IEnumerable<object> Templates)
    {
        public static Shown From(CatalogBook book)
        {
            var lookup = new ActionLookup(book.Actions);
            var types = book.Issues.Types.Where(t => !t.Retired).ToList();
            return new(book.Version,
                types.Select(t => new { t.Id, t.Name }),
                book.Issues.Subtypes.Where(s => !s.Retired && types.Exists(t => t.Id == s.TypeId)).Select(s => new { s.Id, s.TypeId, s.Name }),
                book.Issues.Choices.Select(i => new { i.Id, i.SubtypeId, i.Name, i.NeedsAction, ActionIds = lookup.ActionsFor(i).Select(a => a.Id) }),
                book.Actions.Actions.Where(a => !a.Retired).Select(a => new { a.Id, a.Name, a.NeedsEstimate, TemplateId = a.Template?.Id }),
                book.Templates.Where(t => !t.Retired).Select(t => new { t.Id, t.Name, t.Lines }));
        }
    }
}
