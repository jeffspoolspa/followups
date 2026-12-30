using System.Net;
using Acl.Ion;
using Application.Ports;

namespace Acl.Tests;

public class IonItemsTests
{
    private const string Items = """
        {"items":[{"item":{"itemId":"1","sku":"355667Z","description":"PUMP BASKET, LARGE 6IN","price":39.99,"taxable":true,"workOrder":true},"prices":[]},
        {"item":{"itemId":"2","sku":"C8-58PZ","description":"PUMP BASKET","price":24.99,"taxable":true,"workOrder":true}},
        {"item":{"itemId":"10","sku":"C8-58PZ","description":"PUMP BASKET","price":24.99,"taxable":true,"workOrder":true}},
        {"item":{"itemId":"3","sku":"C8-58PZ","description":"PUMP BASKET","price":24.99,"taxable":true,"workOrder":false}},
        {"item":{"itemId":"4","sku":"Pump Diagnosis","description":"","price":0,"taxable":false,"workOrder":true}}],"next":null}
        """;

    [Fact]
    public async Task Every_word_matches_and_only_work_order_items_are_listed_once()
    {
        using var ion = new Ionservice(Items);
        Assert.Equal([new(new("ION", "item", "10"), "Pump basket", "C8-58PZ", 24.99m, true), new(new("ION", "item", "1"), "Pump basket, large 6IN", "355667Z", 39.99m, true)],
            await ion.Items.Find("basket pump", 20, default));
        Assert.Equal("1", Assert.Single(await ion.Items.Find("355667", 20, default)).Link.Id);
        Assert.Equal(new(new("ION", "item", "4"), "Pump Diagnosis", "Pump Diagnosis", null, false), Assert.Single(await ion.Items.Find("diagnosis", 20, default)));
        Assert.Single(await ion.Items.Find("pump", 1, default));
        Assert.Equal(1, ion.Asked);   // the list is kept, not read for each letter
        ion.Clock.Now += TimeSpan.FromMinutes(11);
        await ion.Items.Find("pump", 1, default);
        Assert.Equal(2, ion.Asked);
    }

    [Fact]
    public async Task A_failure_says_so_and_is_not_kept()
    {
        using var ion = new Ionservice(Items) { Status = HttpStatusCode.BadGateway };
        await Assert.ThrowsAsync<CantLookUp>(() => ion.Items.Find("pump", 20, default));
        ion.Status = HttpStatusCode.OK;
        Assert.NotEmpty(await ion.Items.Find("pump", 20, default));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 30, 15, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Ionservice : HttpMessageHandler
    {
        private readonly string _answer;
        public Ionservice(string answer) => (_answer, Items) = (answer, new(new(this) { BaseAddress = new("https://ion.test/") }, Clock));

        public Clock Clock { get; } = new();
        public IonItems Items { get; }
        public int Asked { get; private set; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asked++;
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(_answer, System.Text.Encoding.UTF8, "application/json") });
        }
    }
}
