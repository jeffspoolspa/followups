using Application.Ports;
using Domain;
using Domain.Events;
using Domain.FollowUps;

namespace Application.FollowUps;

/// <summary>The office starts an action that has no estimate, with what its tool needs. Whatever was picked is looked up again, so only
/// a real one is used. CarryOutActions then has the tool do it.</summary>
public sealed class StartAction(IFollowUps followUps, IVisits visits, ITasks tasks, FindVisitsToMove toMove)
{
    /// <summary>Who the office can pick, by name.</summary>
    public async Task<IReadOnlyList<Person>> Technicians(CancellationToken cancel = default) =>
        [.. (await visits.Technicians(cancel)).OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)];

    public Task QualityControl(Opened opened, Guid actionId, DateOnly date, string technicianId, string check, Stamp stamp, CancellationToken cancel = default) =>
        Start(opened, actionId, async _ => new QualityControlInput(date, await Technician(technicianId, cancel), check), stamp, cancel);

    /// <param name="was">The note the office saw.</param>
    /// <param name="note">The whole new one.</param>
    public Task TaskNote(Opened opened, Guid actionId, string taskId, string was, string note, Stamp stamp, CancellationToken cancel = default) =>
        Start(opened, actionId, async followUp =>
        {
            var task = (await tasks.Find(followUp.Customer, cancel)).FirstOrDefault(t => t.Link.Id == taskId) ?? throw new RuleBroken("That task isn't there any more. Pick it again.");
            if (task.Note != was) throw new RuleBroken("Someone changed this note since you opened it. Open it again.");
            return new TaskNoteInput(task.Link, was, note);
        }, stamp, cancel);

    public Task Reschedule(Opened opened, Guid actionId, string visitId, DateOnly date, string technicianId, Stamp stamp, CancellationToken cancel = default) =>
        Start(opened, actionId, async followUp =>
        {
            var visit = (await toMove.For(followUp, cancel)).FirstOrDefault(v => v.Visit.Link.Id == visitId) ?? throw new RuleBroken("That visit can't be moved any more. Pick it again.");
            return new RescheduleInput(visit.Visit, date, await Technician(technicianId, cancel));
        }, stamp, cancel);

    private async Task Start(Opened opened, Guid actionId, Func<FollowUp, Task<ToolInput>> input, Stamp stamp, CancellationToken cancel)
    {
        var followUp = await opened.Get(followUps, cancel);
        var action = followUp.Actions.FirstOrDefault(a => a.Id == actionId) ?? throw new RuleBroken("That action isn't on this follow-up.");
        followUp.StartAction(action, await input(followUp), stamp);
        await followUps.Save([followUp], cancel);
    }

    private async Task<Person> Technician(string id, CancellationToken cancel) =>
        (await visits.Technicians(cancel)).FirstOrDefault(t => t.Link.Id == id) ?? throw new RuleBroken("Pick a technician.");
}
