using Application.Ports;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>Starts on FollowUpSent: emails and texts the notice, whichever the office chose. Every try carries the event's id, so trying
/// again never makes a second message.</summary>
public sealed class NotifyCustomer(IFollowUps followUps, ICatalogs catalogs, IMessages messages, TimeProvider clock)
{
    public async Task Run(Guid followUpId, Guid sentEvent, CancellationToken cancel = default)
    {
        var followUp = await followUps.Get(followUpId, cancel);
        var to = followUp.History.OfType<FollowUpSent>().Single(e => e.Id == sentEvent).To;
        var notice = Notice.ToAnswer(followUp, (await catalogs.Get(cancel)).Issues);
        if (notice.Groups.Count == 0) return;   // every answer came in by phone first

        // Both are started before either can throw, so one that is down doesn't hold up the other
        var email = to.Email is { } address ? messages.EmailNotice(sentEvent, address, notice, followUp.LinkKey!, cancel) : null;
        var text = to.Phone is { } phone ? messages.TextNotice(sentEvent, phone, notice, followUp.LinkKey!, cancel) : null;
        await Task.WhenAll(new[] { email, text }.OfType<Task>());

        List<string> wrong = [.. new[] { Wrong("email", to.Email, email?.Result), Wrong("text", to.Phone, text?.Result) }.OfType<string>()];
        if (wrong.Count == 0) return;
        var reached = email?.Result == Delivery.Taken || text?.Result == Delivery.Taken;
        if (!reached) await messages.TellOfficeNotSent(sentEvent, followUp.Customer, to, cancel);
        followUp.AddNote($"{string.Join(" ", wrong)}{(reached ? "" : " Call the customer and record their answers here.")}", new Stamp(StartsOn.By, clock.GetUtcNow()));
        await followUps.Save([followUp], cancel);
    }

    private static string? Wrong(string what, string? to, Delivery? ended) => ended switch
    {
        Delivery.Refused => $"The {what} to {to} didn't go.",
        Delivery.Unsure => $"The {what} to {to} may not have gone.",
        _ => null,
    };
}
