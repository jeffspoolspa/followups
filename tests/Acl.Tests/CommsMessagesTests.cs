using System.Net;
using System.Text.Json;
using Acl.Comms;
using Acl.Ion;
using Application.FollowUps;
using Application.Ports;
using Domain.FollowUps;

namespace Acl.Tests;

public class CommsMessagesTests
{
    private static readonly Guid Key = Guid.NewGuid();
    private static readonly Notice Notice = new("7", "Pat", new(2026, 12, 22), "Alex", [new("Equipment", [new(Guid.NewGuid(), "Salt cell", "Calcium", "Clean", 50, true, null)])]);

    [Fact]
    public async Task The_notice_goes_with_its_link_and_the_same_key_every_time()
    {
        using var comms = new Service();
        Assert.Equal(Delivery.Taken, await comms.Messages().EmailNotice(Key, "pat@example.com", Notice, "abc_-1", default));
        Assert.Equal(("/v1/emails", $"{Key}"), (comms.Path, comms.Key));
        var sent = JsonDocument.Parse(comms.Body).RootElement;
        Assert.Equal(("pat@example.com", "transactional", "Items reported during your pool service on December 22"),
            (sent.GetProperty("to").GetString(), sent.GetProperty("purpose").GetString(), sent.GetProperty("subject").GetString()));
        Assert.Contains("href=\"https://pages.test/r/abc_-1\"", sent.GetProperty("html").GetString());
        Assert.Contains("Issue(s):</span>", sent.GetProperty("html").GetString());
        Assert.Contains("Recommended action(s):</span>", sent.GetProperty("html").GetString());
        Assert.DoesNotContain("$", sent.GetProperty("html").GetString());   // prices are only on the page
    }

    [Fact]
    public async Task The_text_has_the_link_and_its_own_key_and_nothing_private()
    {
        using var comms = new Service();
        Assert.Equal(Delivery.Taken, await comms.Messages().TextNotice(Key, "(912) 555-0142", Notice, "abc_-1", default));
        Assert.Equal(("/v1/texts", $"{Key}-text"), (comms.Path, comms.Key));
        var sent = JsonDocument.Parse(comms.Body).RootElement;
        Assert.Equal(("(912) 555-0142", "transactional"), (sent.GetProperty("to").GetString(), sent.GetProperty("purpose").GetString()));
        var body = sent.GetProperty("body").GetString()!;
        Assert.StartsWith("Jeff's Pool & Spa Service\n\nItems reported", body);   // not escaped as HTML
        Assert.Contains("December 22", body);
        Assert.Contains("https://pages.test/r/abc_-1\n", body);
        Assert.DoesNotContain("Pat", body);
        Assert.DoesNotContain("$", body);
        Assert.True(body.All(c => c is '\n' or (>= ' ' and <= '~')), "Anything else more than doubles what a text costs.");
        Assert.InRange(NoticeText.For(Notice, "https://followups-two.vercel.app/r/" + new string('k', 43)).Length, 1, 306);   // two parts
    }

    [Fact]
    public async Task A_text_that_may_have_gone_is_not_tried_again()
    {
        using var comms = new Service { Status = HttpStatusCode.ServiceUnavailable, Answer = """{"status":"unconfirmed"}""" };
        Assert.Equal(Delivery.Unsure, await comms.Messages().TextNotice(Key, "(912) 555-0142", Notice, "abc", default));
        await Assert.ThrowsAsync<HttpRequestException>(() => comms.Messages().EmailNotice(Key, "pat@example.com", Notice, "abc", default));
        comms.Answer = """{"status":"failed","failure":"provider_not_taken"}""";
        await Assert.ThrowsAsync<HttpRequestException>(() => comms.Messages().TextNotice(Key, "(912) 555-0142", Notice, "abc", default));
        (comms.Status, comms.Answer) = (HttpStatusCode.UnprocessableEntity, """{"code":"idempotency_mismatch"}""");
        Assert.Equal(Delivery.Unsure, await comms.Messages().EmailNotice(Key, "pat@example.com", Notice, "abc", default));
        comms.Answer = """{"status":"failed","failure":"suppressed"}""";
        Assert.Equal(Delivery.Refused, await comms.Messages().TextNotice(Key, "(912) 555-0142", Notice, "abc", default));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task What_may_still_go_is_tried_again(HttpStatusCode status)
    {
        using var comms = new Service { Status = status };
        await Assert.ThrowsAsync<HttpRequestException>(() => comms.Messages().EmailNotice(Key, "pat@example.com", Notice, "abc", default));
        await Assert.ThrowsAsync<HttpRequestException>(() => comms.Messages().TextNotice(Key, "(912) 555-0142", Notice, "abc", default));
    }

    [Fact]
    public async Task A_refused_address_is_told_to_the_office_without_a_name_in_the_subject()
    {
        using var comms = new Service { Status = HttpStatusCode.UnprocessableEntity };
        Assert.Equal(Delivery.Refused, await comms.Messages().EmailNotice(Key, "pat@example.com", Notice, "abc", default));
        await comms.Messages().TellOfficeNotSent(Key, new("7", "SAMPLE & CO"), new("pat@example.com"), default);
        var told = JsonDocument.Parse(comms.Body).RootElement;
        Assert.Equal(($"{Key}-office", "office@example.com"), (comms.Key, told.GetProperty("to").GetString()));
        Assert.DoesNotContain("SAMPLE", told.GetProperty("subject").GetString());
        Assert.Contains("SAMPLE &amp; CO", told.GetProperty("html").GetString());
    }

    [Fact]
    public void While_testing_only_the_listed_addresses_can_get_one()
    {
        using var comms = new Service();
        Assert.Null(comms.Messages().WhyNot(new("anyone@example.com")));
        Assert.Null(comms.Messages("me@example.com").WhyNot(new("ME@example.com")));
        Assert.NotNull(comms.Messages("me@example.com").WhyNot(new("anyone@example.com")));
        Assert.Contains("text", comms.Messages("me@example.com").WhyNot(new("me@example.com", "(912) 555-0142")));
        Assert.Null(comms.Messages("me@example.com", "9125550142").WhyNot(new("me@example.com", "(912) 555-0142")));
    }

    [Theory]
    [InlineData("""{"customer":{"email":"pat@example.com; lee@example.com","mobilePhone":"912.555.0142","officePhone":"912-555-0143"}}""", "pat@example.com", "(912) 555-0142")]
    [InlineData("""{"customer":{"email":" ","mobilePhone":"555-0142"}}""", null, null)]
    [InlineData("""{"customer":{"officePhone":"912-555-0143"}}""", null, "(912) 555-0143")]
    public async Task The_address_and_phone_number_on_file_come_from_ION(string answer, string? email, string? phone)
    {
        using var ion = new Service { Answer = answer };
        Assert.Equal(new SendTo(email, phone), await new IonCustomers(ion.Client).ContactOf(new("7", "Pat"), default));
        Assert.Equal("/v2/customers/7", ion.Path);
        ion.Status = HttpStatusCode.NotFound;
        Assert.Equal(new SendTo(null), await new IonCustomers(ion.Client).ContactOf(new("7", "Pat"), default));
        ion.Status = HttpStatusCode.BadGateway;
        await Assert.ThrowsAsync<CantLookUp>(() => new IonCustomers(ion.Client).ContactOf(new("7", "Pat"), default));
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
