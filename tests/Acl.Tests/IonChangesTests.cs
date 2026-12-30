using System.Net;
using Acl.Ion;
using Application.Ports;
using Domain;
using Domain.FollowUps;

namespace Acl.Tests;

/// <summary>Changing a task's note and moving a visit, with ionservice's answers in the shape it gives and made-up customers.</summary>
public class IonChangesTests
{
    private static readonly Customer Pat = new("7", "Pat");
    private static readonly LinkedRecord Task = new("ION", "task", "60"), Entry = new("ION", "calendar entry", "55");
    private static readonly TaskNoteInput NewNote = new(Task, "Bring salt\nGate code", "Try a filter clean");
    private static readonly RescheduleInput Later = new(new(Entry, new(2026, 12, 31), "Sam"), new(2027, 1, 4), new(new("ION", "user", "9"), "Alex (MNT-B)"));

    private static string Tasks(string note = "Bring salt\\r\\nGate code", string deleted = "null") => $$"""
        {"items":[{"task":{"taskId":"60","startsOn":"2026-01-01","endsOn":null,"repeat":"Every4Weeks","note":"{{note}}"},"service":{"label":"SPA CLEAN"},"technicians":[{"label":"MNT-B SA, SAM"}],"provenance":{"version":4,"deletedAt":{{deleted}} } },
        {"task":{"taskId":"61","startsOn":"2026-01-01","endsOn":"2026-02-01","repeat":"Weekly","note":null},"provenance":{"version":1,"deletedAt":null} } ],"next":null}
        """;

    private static string Visits(string date = "2026-12-31", string techId = "8", string techName = "MNT-B SA, SAM", string served = "false") =>
        $$"""{"items":[{"visit":{"calendarId":"55","scheduledDate":"{{date}}","techId":"{{techId}}","techName":"{{techName}}","service":"POOL"},"served":{{served}},"provenance":{"version":3} } ],"next":null}""";

    [Fact]
    public async Task Only_tasks_that_go_on_come_back_with_their_whole_note()
    {
        Assert.Equal([new(Task, "Spa clean", "Every 4 weeks", "Sam", "Bring salt\nGate code")], await new Ion(Tasks()).Tasks.Find(Pat, default));
        Assert.Empty(await new Ion(Tasks(deleted: "\"2026-11-10T04:02:50Z\"")).Tasks.Find(Pat, default));
    }

    [Fact]
    public async Task The_whole_note_is_replaced_on_the_version_that_was_read()
    {
        var (ion, key) = (new Ion(Tasks(), "{}"), Guid.NewGuid());
        Assert.Equal(new Made(Task, null), await ion.Tasks.ReplaceNote(key, Pat, NewNote, default));
        Assert.Equal(("PATCH https://ion.test/v2/customers/7/tasks/60", $"{key}:4", "\"4\"", "{\"note\":\"Try a filter clean\"}"), (ion.Asked, ion.Key, ion.Match, ion.Body));
    }

    [Fact]
    public async Task A_note_already_there_is_done_and_one_someone_changed_is_left_alone()
    {
        var there = new Ion(Tasks("Try a filter clean"));
        Assert.Equal(new Made(Task, null), await there.Tasks.ReplaceNote(Guid.NewGuid(), Pat, NewNote, default));
        var changed = new Ion(Tasks("Something else"));
        Assert.Contains("Someone changed the note", (await changed.Tasks.ReplaceNote(Guid.NewGuid(), Pat, NewNote, default)).Refused);
        Assert.Contains("isn't in ION", (await new Ion(Tasks(deleted: "\"2026-11-10T04:02:50Z\"")).Tasks.ReplaceNote(Guid.NewGuid(), Pat, NewNote, default)).Refused);
        Assert.Null(there.Body ?? changed.Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.UnprocessableEntity, "ION kept only part of it")]
    [InlineData(HttpStatusCode.BadRequest, "Change it in ION")]
    public async Task A_refused_change_says_why(HttpStatusCode status, string why) =>
        Assert.Contains(why, (await new Ion(Tasks(), """{"code":"ion_refused","message":"ION kept only part of it"}""", status).Tasks.ReplaceNote(Guid.NewGuid(), Pat, NewNote, default)).Refused);

    [Fact]
    public async Task One_that_moved_or_did_not_answer_is_tried_again()
    {
        foreach (var status in new[] { HttpStatusCode.Conflict, HttpStatusCode.ServiceUnavailable })
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => new Ion(Tasks(), "{}", status).Tasks.ReplaceNote(Guid.NewGuid(), Pat, NewNote, default));
            await Assert.ThrowsAsync<HttpRequestException>(() => new Ion(Visits(), "{}", status).Visits.Move(Guid.NewGuid(), Pat, Later, default));
        }
    }

    [Fact]
    public async Task One_visit_is_moved_to_a_day_and_technician()
    {
        var (ion, key) = (new Ion(Visits(), "{}"), Guid.NewGuid());
        Assert.Equal(new Made(Entry, null), await ion.Visits.Move(key, Pat, Later, default));
        Assert.Equal(("POST https://ion.test/v2/customers/7/visits/55/reassign", $"{key}:3", "\"3\"", "{\"techId\":\"9\",\"date\":\"2027-01-04\"}"), (ion.Asked, ion.Key, ion.Match, ion.Body));
    }

    [Fact]
    public async Task A_visit_logged_or_moved_since_stays_and_one_already_there_is_done()
    {
        async Task<Made> Move(string visits) => await new Ion(visits).Visits.Move(Guid.NewGuid(), Pat, Later, default);
        Assert.Contains("already logged", (await Move(Visits(served: "true"))).Refused);
        Assert.Contains("was moved in ION", (await Move(Visits(date: "2027-01-02"))).Refused);
        Assert.Contains("was moved in ION", (await Move(Visits(techName: "MNT-B JO, JO"))).Refused);
        Assert.Contains("isn't on that day", (await Move("""{"items":[],"next":null}""")).Refused);
        Assert.Equal(new Made(Entry, null), await Move(Visits(date: "2027-01-04", techId: "9")));
    }

    /// <param name="change">What a change is answered with.</param>
    private sealed class Ion(string read, string? change = null, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? Asked { get; private set; }
        public string? Key { get; private set; }
        public string? Match { get; private set; }
        public string? Body { get; private set; }
        private HttpClient Web => new(this) { BaseAddress = new("https://ion.test/") };
        public IonTasks Tasks => new(Web, Web, TimeProvider.System);
        public IonVisits Visits => new(Web, Web);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var reading = request.Method == HttpMethod.Get;
            if (!reading)
            {
                (Asked, Body) = ($"{request.Method} {request.RequestUri}", await request.Content!.ReadAsStringAsync(cancel));
                (Key, Match) = (request.Headers.GetValues("Idempotency-Key").Single(), request.Headers.GetValues("If-Match").Single());
            }
            return new(reading ? HttpStatusCode.OK : status) { Content = new StringContent(reading ? read : change!, System.Text.Encoding.UTF8, "application/json") };
        }
    }
}
