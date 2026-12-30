using System.Net;
using System.Text.Json;
using Acl.Comms;
using Acl.Ion;
using Application.FollowUps;
using Application.Ports;

namespace Acl.Tests;

public class CommsMessagesTests
{
    private static readonly Guid Key = Guid.NewGuid();
    private static readonly Notice Notice = new("7", "Pat", new(2026, 12, 22), "Alex", [new("Equipment", [new(Guid.NewGuid(), "Salt cell", "Calcium", "Clean", 50, true, null)])]);

    [Fact]
    public async Task The_notice_goes_with_its_link_and_the_same_key_every_time()
    {
        using var comms = new Service();
        Assert.True(await comms.Messages().SendNotice(Key, "pat@example.com", Notice, "abc_-1", default));
        Assert.Equal(("/v1/emails", $"{Key}"), (comms.Path, comms.Key));
        var sent = JsonDocument.Parse(comms.Body).RootElement;
        Assert.Equal(("pat@example.com", "transactional", "Items reported during your pool service on December 22"),
            (sent.GetProperty("to").GetString(), sent.GetProperty("purpose").GetString(), sent.GetProperty("subject").GetString()));
        Assert.Contains("href=\"https://pages.test/r/abc_-1\"", sent.GetProperty("html").GetString());
        Assert.DoesNotContain("$", sent.GetProperty("html").GetString());   // prices are only on the page
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task What_may_still_go_is_tried_again(HttpStatusCode status)
    {
        using var comms = new Service { Status = status };
        await Assert.ThrowsAsync<HttpRequestException>(() => comms.Messages().SendNotice(Key, "pat@example.com", Notice, "abc", default));
    }

    [Fact]
    public async Task A_refused_address_is_told_to_the_office_without_a_name_in_the_subject()
    {
        using var comms = new Service { Status = HttpStatusCode.UnprocessableEntity };
        Assert.False(await comms.Messages().SendNotice(Key, "pat@example.com", Notice, "abc", default));
        await comms.Messages().TellOfficeNotSent(Key, new("7", "SAMPLE & CO"), "pat@example.com", default);
        var told = JsonDocument.Parse(comms.Body).RootElement;
        Assert.Equal(($"{Key}-office", "office@example.com"), (comms.Key, told.GetProperty("to").GetString()));
        Assert.DoesNotContain("SAMPLE", told.GetProperty("subject").GetString());
        Assert.Contains("SAMPLE &amp; CO", told.GetProperty("html").GetString());
    }

    [Fact]
    public void While_testing_only_the_listed_addresses_can_get_one()
    {
        using var comms = new Service();
        Assert.Null(comms.Messages().WhyNot("anyone@example.com"));
        Assert.Null(comms.Messages("me@example.com").WhyNot("ME@example.com"));
        Assert.NotNull(comms.Messages("me@example.com").WhyNot("anyone@example.com"));
    }

    [Theory]
    [InlineData("""{"customer":{"email":"pat@example.com; lee@example.com"}}""", "pat@example.com")]
    [InlineData("""{"customer":{"email":" "}}""", null)]
    [InlineData("""{"customer":{}}""", null)]
    public async Task The_address_on_file_comes_from_ION(string answer, string? expected)
    {
        using var ion = new Service { Answer = answer };
        Assert.Equal(expected, await new IonCustomers(ion.Client).EmailOf(new("7", "Pat"), default));
        Assert.Equal("/v2/customers/7", ion.Path);
        ion.Status = HttpStatusCode.NotFound;
        Assert.Null(await new IonCustomers(ion.Client).EmailOf(new("7", "Pat"), default));
        ion.Status = HttpStatusCode.BadGateway;
        await Assert.ThrowsAsync<CantLookUp>(() => new IonCustomers(ion.Client).EmailOf(new("7", "Pat"), default));
    }

    private sealed class Service : HttpMessageHandler
    {
        public Service() => Client = new(this) { BaseAddress = new("https://service.test") };
        public HttpClient Client { get; }
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        public string Answer { get; set; } = "{}";
        public string Path { get; private set; } = "";
        public string Key { get; private set; } = "";
        public string Body { get; private set; } = "";
        public CommsMessages Messages(params string[] onlyTo) => new(Client, new("https://pages.test"), "office@example.com", onlyTo);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Path = request.RequestUri!.AbsolutePath;
            Key = request.Headers.TryGetValues("Idempotency-Key", out var keys) ? keys.Single() : "";
            Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancel);
            return new(Status) { Content = new StringContent(Answer, System.Text.Encoding.UTF8, "application/json") };
        }
    }
}
