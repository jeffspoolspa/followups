using System.Security.Claims;
using System.Text.Json.Serialization;
using Application.Catalogs;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.Events;
using Infrastructure.Workers;
using Presentation.SignIn;

namespace Presentation.Office;

/// <summary>What the catalog page in web/ reads and saves. It gives what is in use, and takes what one press of Save changed.</summary>
internal static class CatalogApi
{
    public static void MapCatalogApi(this WebApplication app)
    {
        app.MapGet("/api/catalog", async (ICatalogs catalogs, CancellationToken cancel) => Shown.From(await catalogs.Get(cancel)));

        app.MapGet("/api/parts-and-services", (string words, FindPartsAndServices find, CancellationToken cancel) => find.Run(words, cancel)).AddEndpointFilter(Refusals.Say);

        app.MapPost("/api/catalog", async (Saved saved, ICatalogs catalogs, EditCatalog edit, EventWorker worker, TimeProvider clock, ClaimsPrincipal person, CancellationToken cancel) =>
        {
            var book = await catalogs.Get(cancel);
            CatalogMoved.Check(book, saved.Version);
            await edit.Run([.. saved.Edits.Select(e => e.In(book))], saved.Version, new Stamp(person.Email(), clock.GetUtcNow()), cancel);
            await worker.RunNow(cancel);
            return Shown.From(await catalogs.Get(cancel));
        }).AddEndpointFilter(Refusals.Say);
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

    public sealed record TypeRow(Guid Id, string Name, bool Retired = false) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SaveType(new(Id, Name.Trim(), Retired));
    }

    public sealed record SubtypeRow(Guid Id, Guid TypeId, string Name, bool Retired = false) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SaveSubtype(new(Id, TypeId, Name.Trim(), Retired));
    }

    public sealed record IssueRow(Guid Id, Guid SubtypeId, string Name, bool NeedsAction = true, bool Retired = false, IssueDetails? Details = null) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SaveIssue(new(Id, SubtypeId, Name.Trim(), NeedsAction, Retired,
            Details is not { } d ? null : IssueDetails.From(d.Why, d.Included, d.Separate, d.HowOften)));
    }

    public sealed record ActionRow(Guid Id, string Name, [property: JsonRequired, JsonConverter(typeof(JsonStringEnumConverter<Tool>))] Tool Tool, Guid? TemplateId, bool Retired = false) : Change
    {
        public override CatalogEdit In(CatalogBook book) => new SaveAction(new(Id, Name.Trim(), Tool,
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
                book.Issues.Choices.Select(i => new { i.Id, i.SubtypeId, i.Name, i.NeedsAction, i.Details, ActionIds = lookup.ActionsFor(i).Select(a => a.Id) }),
                book.Actions.Actions.Where(a => !a.Retired).Select(a => new { a.Id, a.Name, Tool = a.Tool.ToString(), TemplateId = a.Template?.Id }),
                book.Templates.Where(t => !t.Retired).Select(t => new { t.Id, t.Name, t.Lines }));
        }
    }
}
