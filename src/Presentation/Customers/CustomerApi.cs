using Application.FollowUps;
using Presentation.Office;

namespace Presentation.Customers;

/// <summary>What the customer's page in web/ reads and sends. Nobody signs in: the long random key in the link is what lets them in.</summary>
internal static class CustomerApi
{
    public static void MapCustomerApi(this WebApplication app)
    {
        var link = app.MapGroup("/api/links/{key}").AllowAnonymous().AddEndpointFilter(Refusals.Say);

        link.MapGet("", async (string key, OpenLink open, CancellationToken cancel) => Shown(await open.Run(key, cancel)));

        link.MapPost("", async (string key, Answers answers, RecordOutcome record, OpenLink open, TimeProvider clock, CancellationToken cancel) =>
        {
            await record.ByLink(key, answers.Approved, answers.Denied, clock.GetUtcNow(), cancel);
            return Shown(await open.Run(key, cancel));
        });
    }

    public sealed record Answers(IReadOnlyList<Guid> Approved, IReadOnlyList<Guid> Denied);

    /// <summary>The page never names the customer, in case the link is passed on.</summary>
    internal static object Shown(Notice notice) => new
    {
        notice.AccountId, notice.VisitDate, notice.Technician, HandlingOne = Notice.Handling(1), HandlingMany = Notice.Handling(2),
        Groups = notice.Groups.Select(g => new
        {
            g.Type, Items = g.Items.Select(i => new { i.ActionId, i.Name, i.Reported, i.NextStep, i.Price, i.Taxed, Answer = i.Answer?.ToString(),
                Details = i.Details?.Select(d => new { d.Issues, Says = d.Says.Select(s => new { About = s.About.ToString(), s.Text }) }) }),
        }),
    };
}
