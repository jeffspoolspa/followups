using System.Net;
using Acl.Ion;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.FollowUps;

namespace Acl.Tests;

/// <summary>ionservice's answers, in the shape it gave for ION's test customer.</summary>
public class IonWorkOrdersTests
{
    private static readonly Customer Pat = new("7", "Pat");
    private const string Items = """{"items":[{"item":{"itemId":"4","sku":"LABOR","description":"LABOR","price":135,"taxable":false,"workOrder":true}}],"next":null}""";

    private static string Order(string number, string type, string schedule, string lines = "", string more = "") =>
        $$$"""{"workOrder":{"workOrderNumber":"{{{number}}}","date":"2026-12-16","type":{"id":"{{{type}}}","label":"GENERAL SERVICE"},"scheduleStatus":"{{{schedule}}}","description":" Two lines ","totalCharges":149.25,"lines":[{{{lines}}}]}{{{more}}}}""";

    [Fact]
    public async Task Open_estimates_and_work_that_was_not_cancelled_come_back_at_their_stage()
    {
        using var ion = new Ionservice($$"""{"items":[{{string.Join(',', Order("1", "41172", "Scheduled"), Order("2", "41172", "Closed"), Order("3", "35197", "Scheduled"), Order("4", "35197", "Closed"),
            Order("5", "35197", "Cancelled"), Order("6", "35194", "Scheduled"), Order("7", "35197", "Scheduled", more: ",\"numberOnly\":true"))}}],"next":null}""");
        var found = await ion.Orders.Find(Pat, new(2025, 12, 30), default);
        Assert.Equal([("1", WorkStage.Estimate), ("3", WorkStage.Scheduled), ("4", WorkStage.Done)], found.Select(w => (w.Link.Id, w.Stage)));
        Assert.Equal((new LinkedRecord("ION", "work order", "3"), new DateOnly(2026, 12, 16), "General service", "Two lines", 149.25m), (found[1].Link, found[1].Date, found[1].Work, found[1].About, found[1].Total));
        Assert.Contains("https://ion.test/v2/customers/7/work-orders?from=2025-12-30&limit=1000", ion.Asked);
    }

    [Fact]
    public async Task Only_an_estimate_says_when_it_was_sent_on_the_office_s_day()
    {
        static string Sent(string order) => order.Replace("\"totalCharges\"", "\"lastSent\":\"2026-12-09T03:29:00+00:00\",\"totalCharges\"");
        using var ion = new Ionservice($$"""{"items":[{{string.Join(',', Sent(Order("1", "41172", "Scheduled")), Order("2", "41172", "Scheduled"), Sent(Order("3", "35197", "Scheduled")))}}],"next":null}""");
        Assert.Equal([new DateOnly(2026, 12, 8), null, null], (await ion.Orders.Find(Pat, default, default)).Select(w => w.Sent));
    }

    [Fact]
    public async Task A_line_is_priced_each_and_tied_to_the_live_list_by_its_part_number()
    {
        using var ion = new Ionservice($$"""{"items":[{{Order("1", "41172", "Scheduled", """
            {"sku":"labor","description":"LABOR","taxable":false,"quantity":2.0,"salesPrice":270.00},{"sku":"LABOR","description":"LABOR","taxable":false,"quantity":1.5,"salesPrice":149.25},
            {"sku":"GONE","description":"Lid, custom","taxable":true,"quantity":3.0,"salesPrice":10.00}
            """)}}],"next":null}""");
        LinkedRecord labor = new("ION", "item", "4");
        Assert.Equal([new("Labor", 2, 135, false, labor), new("Labor (1.5)", 1, 149.25m, false, labor), new Line("Lid, custom (3)", 1, 10, true)],
            Assert.Single(await ion.Orders.Find(Pat, default, default)).Lines);
    }

    [Theory]
    [InlineData(WorkStage.Estimate, "\"typeId\":\"41172\"", "\"statusId\":\"2627\"")]
    [InlineData(WorkStage.Scheduled, "\"typeId\":\"35197\"", "\"assignedToId\":\"14912\"")]
    public async Task Ours_is_made_with_the_part_numbers_ION_finds_items_by(WorkStage stage, string type, string also)
    {
        using var ion = new Ionservice("""{"state":"Done","ionId":"5264355"}""");
        var key = Guid.NewGuid();
        Assert.Equal(new Made(new("ION", "work order", "5264355"), null), await ion.Orders.Make(key, New(stage, "4"), default));
        Assert.Equal(key.ToString(), ion.Key);
        foreach (var said in new[] { type, also, "\"customerId\":\"7\"", "\"date\":\"2026-12-30\"", "\"description\":\"Clean: Calcium\"", "\"lines\":[{\"itemId\":\"4\",\"sku\":\"LABOR\",\"quantity\":2,\"price\":50}]" })
            Assert.Contains(said, ion.Body);
        Assert.DoesNotContain("null", ion.Body);
    }

    [Fact]
    public async Task An_item_no_longer_listed_is_refused_before_ION_is_asked()
    {
        using var ion = new Ionservice("{}");
        Assert.Contains("Labor is no longer on ION's list", (await ion.Orders.Make(Guid.NewGuid(), New(WorkStage.Scheduled, "99"), default)).Refused);
        Assert.Null(ion.Body);
    }

    [Fact]
    public async Task No_answer_is_not_the_same_as_nothing_found()
    {
        using var down = new Ionservice("{}", HttpStatusCode.BadGateway);
        await Assert.ThrowsAsync<CantLookUp>(() => down.Orders.Find(Pat, default, default));
        await Assert.ThrowsAsync<HttpRequestException>(() => down.Orders.Make(Guid.NewGuid(), New(WorkStage.Scheduled, "4"), default));
    }

    private static readonly LinkedRecord Approved = new("ION", "work order", "5");
    private const string Plan = """{"seen":"9f2c","changes":[{"field":"typeId","before":"41172 ESTIMATE","after":"35197"}],"totalAfter":50.00}""";

    [Fact]
    public async Task An_approved_estimate_is_made_a_general_work_order_as_it_was_seen()
    {
        using var ion = new Ionservice("""{"state":"Done","ionId":"5"}""") { Preview = Plan };
        var key = Guid.NewGuid();
        Assert.Equal(new Accepted(50, null), await ion.Orders.Accept(key, Approved, default));
        Assert.Equal(["https://ion.test/v2/work-orders/5/changes/preview", "https://ion.test/v2/work-orders/5/changes"], ion.Asked);
        Assert.Equal(($"{key}:9f2c", """{"seen":"9f2c","typeId":"35197","billingTypeId":"1"}"""), (ion.Key, ion.Body));
    }

    [Fact]
    public async Task One_already_changed_is_done_without_asking_again()
    {
        using var ion = new Ionservice("{}") { Preview = """{"seen":"9f2c","changes":[],"totalAfter":50.00}""" };
        Assert.Equal(new Accepted(50, null), await ion.Orders.Accept(Guid.NewGuid(), Approved, default));
        Assert.Single(ion.Asked);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"state":"Failed","error":"work order 5 changed in ION since the preview"}""", "changed in ION since")]
    [InlineData(HttpStatusCode.OK, """{"state":"Done","ionId":"5","error":"differs: typeId 41172"}""", "it differs: typeId 41172")]
    [InlineData(HttpStatusCode.OK, """{"state":"Unknown"}""", "without answering")]
    [InlineData(HttpStatusCode.Conflict, """{"title":"Writes.Refused","detail":"work order 5 already has invoice 9"}""", "already has invoice 9")]
    [InlineData(HttpStatusCode.Conflict, """{"title":"Writes.SwitchedOff","detail":"Writes:Execute:WorkOrderEdit is off"}""", "ION couldn't take it.")]
    public async Task One_ION_would_not_change_says_why(HttpStatusCode status, string answer, string why)
    {
        using var ion = new Ionservice(answer, status) { Preview = Plan };
        var (total, refused) = await ion.Orders.Accept(Guid.NewGuid(), Approved, default);
        Assert.Null(total);
        Assert.Contains(why, refused);
    }

    [Fact]
    public async Task A_change_not_known_to_be_saved_is_tried_again()
    {
        using var waiting = new Ionservice("""{"state":"Pending"}""", HttpStatusCode.Accepted) { Preview = Plan };
        using var down = new Ionservice("{}", HttpStatusCode.ServiceUnavailable);
        foreach (var ion in new[] { waiting, down }) await Assert.ThrowsAsync<HttpRequestException>(() => ion.Orders.Accept(Guid.NewGuid(), Approved, default));
    }

    private static NewWorkOrder New(WorkStage stage, string item) =>
        new(Pat, stage, new(2026, 12, 30), "Clean: Calcium", Estimate.Restore(Guid.NewGuid(), [new("Labor", 2, 50, false, new("ION", "item", item))], false, null));

    private sealed class Ionservice : HttpMessageHandler
    {
        private readonly string _answer;
        private readonly HttpStatusCode _status;
        private readonly IonItems _items;

        public Ionservice(string answer, HttpStatusCode status = HttpStatusCode.OK)
        {
            (_answer, _status) = (answer, status);
            _items = new(Client, TimeProvider.System);
        }

        private HttpClient Client => new(this, disposeHandler: false) { BaseAddress = new("https://ion.test/") };
        public IonWorkOrders Orders => new(Client, Client, _items);
        /// <summary>What a preview is answered with, if not the same.</summary>
        public string? Preview { get; init; }
        public List<string> Asked { get; } = [];
        public string? Key { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var list = request.RequestUri!.AbsolutePath == "/v2/items";
            Asked.Add(request.RequestUri.ToString());
            if (Preview is not null && request.RequestUri.AbsolutePath.EndsWith("/preview")) return new(HttpStatusCode.OK) { Content = new StringContent(Preview, System.Text.Encoding.UTF8, "application/json") };
            if (request.Content is { } sent && request.Headers.Contains("Idempotency-Key")) (Body, Key) = (await sent.ReadAsStringAsync(cancel), request.Headers.GetValues("Idempotency-Key").Single());
            return new(list ? HttpStatusCode.OK : _status) { Content = new StringContent(list ? Items : _answer, System.Text.Encoding.UTF8, "application/json") };
        }

        protected override void Dispose(bool disposing) { _items.Dispose(); base.Dispose(disposing); }
    }
}
