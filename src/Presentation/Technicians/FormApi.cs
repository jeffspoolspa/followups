using System.Security.Claims;
using Application.FollowUps;
using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;
using Infrastructure.Workers;
using Presentation.Office;
using Presentation.SignIn;

namespace Presentation.Technicians;

/// <summary>What the technicians' form reads and sends. It is in the tech app, which calls this as the technician who is signed in.
/// It gives the issues only: actions and prices are the office's.</summary>
internal static class FormApi
{
    public static void MapFormApi(this WebApplication app)
    {
        var form = app.MapGroup("/api/form").RequireAuthorization(OfficeStaff.OrTechnicians).AddEndpointFilter(Refusals.Say);

        form.MapGet("/issues", async (ICatalogs catalogs, CancellationToken cancel) =>
        {
            var issues = (await catalogs.Get(cancel)).Issues;
            var choices = issues.Choices.ToLookup(i => i.SubtypeId);
            var subtypes = issues.Subtypes.Where(s => !s.Retired).ToLookup(s => s.TypeId);
            // One with nothing in it yet is still a place to pick Other
            return issues.Types.Where(t => !t.Retired).Select(t => new
            {
                t.Id, t.Name,
                Subtypes = subtypes[t.Id].Select(s => new { s.Id, s.Name, Issues = choices[s.Id].Select(i => new { i.Id, i.Name }) }),
            });
        });

        form.MapPost("/follow-ups", async (Sent sent, SubmitFollowUp submit, EventWorker worker, TimeProvider clock, ClaimsPrincipal person, CancellationToken cancel) =>
        {
            if (sent.Id.Version != 7) throw new RuleBroken("A follow-up needs its own id.");
            var submission = new Submission(new Customer(sent.CustomerId.Trim(), sent.CustomerName.Trim()), null, sent.Technician.Trim(), sent.EquipmentOff,
                [.. sent.Issues.Select(i => new Found(i.CatalogIssueId, i.Note.Trim(), [.. i.Photos.Select(key => new Photo(key))], i.TypeId, i.SubtypeId, i.Label))], sent.Id);
            var id = await submit.Run(submission, new Stamp(person.Email(), clock.GetUtcNow()), cancel);
            await worker.RunNow(cancel);
            return new { id };
        });
    }

    /// <param name="Id">Made on the phone, in time order, so sending it again after a lost signal adds nothing.</param>
    public sealed record Sent(Guid Id, string CustomerId, string CustomerName, string Technician, bool EquipmentOff, IReadOnlyList<SentIssue> Issues);
    /// <param name="CatalogIssueId">Empty for Other, with its label and the type and subtype it was picked under, if any.</param>
    public sealed record SentIssue(Guid? CatalogIssueId, Guid? TypeId, Guid? SubtypeId, string Note, IReadOnlyList<string> Photos, string? Label = null);
}
