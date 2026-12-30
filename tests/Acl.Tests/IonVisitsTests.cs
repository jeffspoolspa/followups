using System.Net;
using Acl.Ion;
using Application.Ports;
using Domain;
using Domain.FollowUps;

namespace Acl.Tests;

/// <summary>ionservice's answers, in the shape its client guide gives, with made-up customers.</summary>
public class IonVisitsTests
{
    private static readonly Customer Pat = new("7", "Pat");
    private static readonly DateOnly Day = new(2026, 12, 23);
    private static readonly Visit Linked = new(new("ION", "calendar entry", "55"), Day, "Alex");

    [Fact]
    public async Task ION_calendar_entries_come_back_as_visits()
    {
        var ion = new Ionservice("""
            {"items":[{"visit":{"calendarId":"55","customerId":"7","scheduledDate":"2026-12-23","techName":"MNT-B AL, ALEX B","service":"POOL MAINTENANCE 60"},"served":true},
            {"visit":{"calendarId":"56","customerId":"7","scheduledDate":"2026-12-22","techName":"EST, OUT (BWK)","service":null},"served":false}],"next":null}
            """);
        var found = await ion.Visits.Find(Pat, Day.AddDays(-3), Day.AddDays(3), default);
        Assert.Equal([new(new(new("ION", "calendar entry", "55"), Day, "Alex B"), "Pool maintenance 60"),
            new(new(new("ION", "calendar entry", "56"), Day.AddDays(-1), "EST, OUT (BWK)"), "")], found);
        Assert.Equal("https://ion.test/v2/customers/7/visits?from=2026-12-20&to=2026-12-26", ion.Asked);
    }

    [Fact]
    public async Task Only_the_linked_visits_logs_come_back_without_empty_readings()
    {
        var ion = new Ionservice("""
            {"items":[{"log":{"calendarId":"55","bodyName":"SPA","submitterName":"MNT-B AL, ALEX","timeIn":"14:06:00","timeOut":null,"failureReasonName":null,"comment":" Added acid ",
            "readings":[{"label":"pH","value":"8"},{"label":"FILTER PSI BEFORE","value":"5"},{"label":"Cloudy Water","value":""}],"consumables":[{"itemId":"1","description":"SALT 40LB","quantity":0.5000}]},
            "photos":[{"url":"https://files.test/a.jpg","thumbnailUrl":"https://files.test/t.jpg"},{"url":"javascript:alert(1)","thumbnailUrl":null}]},
            {"log":{"calendarId":"99","bodyName":"Pool"},"photos":[]}],"next":null}
            """);
        var log = Assert.Single(await ion.Visits.LogsOf(Pat, Linked, default));
        Assert.Equal(("Spa", "Alex", new TimeOnly(14, 6), null, null, "Added acid"), (log.Body, log.Technician, log.In, log.Out, log.NotDone, log.Note));
        Assert.Equal([new("pH", "8"), new("Filter PSI before", "5")], log.Readings);
        Assert.Equal(new Used("SALT 40LB", 0.5m), Assert.Single(log.Chemicals));
        Assert.Equal(new PhotoLink("https://files.test/a.jpg", "https://files.test/t.jpg"), Assert.Single(log.Photos));
    }

    [Fact]
    public async Task No_such_customer_is_no_visits_and_a_failure_says_so()
    {
        Assert.Empty(await new Ionservice("{}", HttpStatusCode.NotFound).Visits.Find(Pat, Day, Day, default));
        foreach (var down in new[] { new Ionservice("{}", HttpStatusCode.BadGateway), new Ionservice("<html>") })
            await Assert.ThrowsAsync<CantLookUp>(() => down.Visits.Find(Pat, Day, Day, default));
    }

    [Fact]
    public async Task A_quality_control_visit_is_a_task_for_one_day_that_tells_the_customer_nothing()
    {
        var ion = new Ionservice("""{"id":3,"state":"Done","ionId":"6191602"}""");
        var visit = new QualityVisit(Guid.NewGuid(), new(2026, 12, 31), new(new("ION", "user", "9"), "Alex"), "Green walls", null, null);
        Assert.Equal(new Scheduled(new("ION", "task", "6191602"), null), await ion.Visits.Schedule(visit.Id, Pat, visit, default));
        Assert.Equal(("https://ion.test/v2/tasks", visit.Id.ToString()), (ion.Asked, ion.Key));
        foreach (var said in new[] { "\"customerId\":\"7\"", "\"day\":\"Thursday\",\"techId\":\"9\"", "\"startsOn\":\"2026-12-31\",\"endsOn\":\"2026-12-31\"", "\"serviceTypeId\":\"1271674\",\"profileId\":\"11395\"",
            "Quality Control Visit Due To: Green walls", "\"sendLog\":false,\"sendConsumables\":false,\"sendTechNote\":false,\"sendFiles\":false" }) Assert.Contains(said, ion.Body);
        Assert.DoesNotContain("itemCost", ion.Body);
    }

    [Theory]
    [InlineData("""{"state":"Failed","error":"No such technician"}""", HttpStatusCode.OK, "No such technician")]
    [InlineData("""{"state":"Unknown"}""", HttpStatusCode.OK, "Look in ION before asking again")]
    [InlineData("{}", HttpStatusCode.BadRequest, "Add it in ION")]
    public async Task A_refused_one_says_why(string answer, HttpStatusCode status, string why) =>
        Assert.Contains(why, (await new Ionservice(answer, status).Visits.Schedule(Guid.NewGuid(), Pat, new(Guid.NewGuid(), Day, new(new("ION", "user", "9"), "Alex"), "Look", null, null), default)).Refused);

    [Fact]
    public async Task One_still_on_its_way_is_asked_for_again()
    {
        foreach (var later in new[] { new Ionservice("""{"state":"Pending"}""", HttpStatusCode.Accepted), new Ionservice("{}", HttpStatusCode.BadGateway) })
            await Assert.ThrowsAsync<HttpRequestException>(() => later.Visits.Schedule(Guid.NewGuid(), Pat, new(Guid.NewGuid(), Day, new(new("ION", "user", "9"), "Alex"), "Look", null, null), default));
    }

    [Fact]
    public async Task Only_a_tasks_own_logs_come_back()
    {
        // the same answer serves both questions: the task's visits, and the customer's logs
        var ion = new Ionservice("""
            {"items":[{"taskId":"77","visit":{"calendarId":"55","scheduledDate":"2026-12-23"},"log":{"calendarId":"55","bodyName":"POOL"}},
            {"taskId":"78","visit":{"calendarId":"56","scheduledDate":"2026-12-23"},"log":{"calendarId":"56","bodyName":"SPA"}}],"next":null}
            """);
        Assert.Equal("Pool", Assert.Single(await ion.Visits.LogsOf(Pat, new LinkedRecord("ION", "task", "77"), Day, default)).Body);
    }

    [Fact]
    public async Task Only_people_who_do_visits_can_be_sent()
    {
        var ion = new Ionservice("""{"items":[{"user":{"userId":"9","name":"MNT-B AL, ALEX"}},{"user":{"userId":"8","name":"SVC-B JO, JO"}},{"user":{"userId":"7","name":"EST, OUT (BWK)"}},{"user":{"userId":"6","name":null}}],"next":null}""");
        Assert.Equal([new(new("ION", "user", "9"), "Alex (MNT-B)"), new(new("ION", "user", "8"), "Jo (SVC-B)")], await ion.Visits.Technicians(default));
    }

    private sealed class Ionservice(string answer, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? Asked { get; private set; }
        public string? Key { get; private set; }
        public string? Body { get; private set; }
        public IonVisits Visits => new(new(this) { BaseAddress = new("https://ion.test/") });

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Key = request.Headers.TryGetValues("Idempotency-Key", out var keys) ? keys.Single() : null;
            Body = request.Content is { } sent ? await sent.ReadAsStringAsync(cancel) : null;
            Asked = request.RequestUri!.ToString();
            return new HttpResponseMessage(status) { Content = new StringContent(answer, System.Text.Encoding.UTF8, "application/json") };
        }
    }
}
