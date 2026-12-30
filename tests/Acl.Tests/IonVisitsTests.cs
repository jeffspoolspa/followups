using System.Net;
using Acl.Ion;
using Application.Ports;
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

    private sealed class Ionservice(string answer, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? Asked { get; private set; }
        public IonVisits Visits => new(new(this) { BaseAddress = new("https://ion.test/") });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asked = request.RequestUri!.ToString();
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(answer, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
