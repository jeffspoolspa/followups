using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;
using Domain.Catalogs;
using Domain.Events;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Presentation.SignIn;

namespace Presentation.Tests;

/// <summary>The whole app over its real routes, with the catalogs in memory and Supabase played by <see cref="Supabase"/>.</summary>
public class CatalogPageTests : IAsyncDisposable
{
    private const string Office = "pat@example.com", Technician = "tech@example.com";
    private readonly Memory _catalogs = new();
    private readonly Supabase _supabase = new();
    private readonly WebApplicationFactory<Program> _app;

    public CatalogPageTests() => _app = Start(Office);

    private WebApplicationFactory<Program> Start(string emails) => new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
    {
        host.UseSetting("Migrate", "false");
        host.UseSetting("Office:Emails", emails);
        host.UseSetting("Supabase:Url", "https://supabase.test");
        host.UseSetting("Supabase:PublishableKey", "publishable");
        host.ConfigureTestServices(services =>
        {
            services.AddSingleton<ICatalogs>(_catalogs);
            services.AddHttpClient<SupabaseAccounts>().ConfigurePrimaryHttpMessageHandler(() => _supabase);
        });
    });

    private HttpClient Browser() => _app.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });

    private async Task<HttpClient> SignedIn()
    {
        var browser = Browser();
        Assert.Equal(HttpStatusCode.NoContent, await SignIn(browser, Office, "right"));
        return browser;
    }

    private static async Task<HttpStatusCode> SignIn(HttpClient browser, string email, string password) =>
        (await browser.PostAsJsonAsync("/sign-in", new { email, password })).StatusCode;

    [Fact]
    public async Task Without_signing_in_there_is_only_the_sign_in_page()
    {
        var browser = Browser();
        Assert.Equal("/sign-in", (await browser.GetAsync("/catalog")).Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/sign-in")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/catalog")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsJsonAsync("/api/catalog", new { version = 0, edits = Array.Empty<object>() })).StatusCode);
    }

    [Fact]
    public async Task Only_the_office_list_with_the_right_password_gets_in()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await SignIn(Browser(), Office, "wrong"));
        var asked = _supabase.Asked;
        Assert.Equal(HttpStatusCode.Unauthorized, await SignIn(Browser(), Technician, "right"));
        Assert.Equal(asked, _supabase.Asked);
        Assert.Equal(HttpStatusCode.NoContent, await SignIn(Browser(), " PAT@example.com ", "right"));
    }

    [Fact]
    public async Task Ten_tries_for_an_email_then_even_the_right_password_waits()
    {
        for (var n = 0; n < 10; n++) await SignIn(Browser(), Office, "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, await SignIn(Browser(), Office, "right"));
        Assert.Equal(10, _supabase.Asked);
    }

    [Fact]
    public async Task Signing_out_ends_it()
    {
        var browser = await SignedIn();
        await browser.PostAsync("/sign-out", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/catalog")).StatusCode);
    }

    [Fact]
    public async Task One_press_of_save_is_saved_together_under_who_did_it_and_comes_back()
    {
        var browser = await SignedIn();
        var (type, subtype, issue, action, template) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(browser, 0, new { kind = "template", id = template, name = "Clean", lines = new[] { new { item = " Clean ", quantity = 1, price = 50.25, taxed = true } } });
        var book = await Save(browser, 1,
            new { kind = "type", id = type, name = "Equipment" },
            new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = issue, subtypeId = subtype, name = "Calcium", needsAction = true },
            new { kind = "action", id = action, name = "Clean", needsEstimate = true, templateId = template },
            new { kind = "matches", issueId = issue, actionIds = new[] { action } });

        Assert.Equal(2, book.GetProperty("version").GetInt32());
        Assert.Equal(action, book.GetProperty("issues")[0].GetProperty("actionIds")[0].GetGuid());
        Assert.Equal(template, book.GetProperty("actions")[0].GetProperty("templateId").GetGuid());
        Assert.Equal(new Line("Clean", 1, 50.25m, true), Assert.Single(_catalogs.Book.Templates[0].Lines));
        Assert.All(_catalogs.Happened, e => Assert.Equal(Office, e.Stamp.By));
        Assert.Equal(6, _catalogs.Happened.Count);
    }

    [Fact]
    public async Task A_broken_rule_or_an_older_page_is_refused_with_why()
    {
        var browser = await SignedIn();
        var unnamed = await browser.PostAsJsonAsync("/api/catalog", new { version = 0, edits = new[] { new { kind = "type", id = Guid.NewGuid(), name = " " } } });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "It needs a name."), (unnamed.StatusCode, await Problem(unnamed)));
        var older = await browser.PostAsJsonAsync("/api/catalog", new { version = 7, edits = new[] { new { kind = "type", id = Guid.NewGuid(), name = "Water" } } });
        Assert.Equal(HttpStatusCode.Conflict, older.StatusCode);
        Assert.Empty(_catalogs.Happened);
    }

    [Fact]
    public async Task Retired_rows_are_off_the_page()
    {
        var browser = await SignedIn();
        var id = Guid.NewGuid();
        await Save(browser, 0, new { kind = "action", id, name = "Return visit", needsEstimate = false });
        var book = await Save(browser, 1, new { kind = "action", id, name = "Return visit", needsEstimate = false, retired = true });
        Assert.Equal(0, book.GetProperty("actions").GetArrayLength());
        Assert.True(Assert.Single(_catalogs.Book.Actions.Actions).Retired);
    }

    private static async Task<JsonElement> Save(HttpClient browser, int version, params object[] edits)
    {
        var answer = await browser.PostAsJsonAsync("/api/catalog", new { version, edits });
        Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync());
        return await answer.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<string?> Problem(HttpResponseMessage answer) =>
        (await answer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("problem").GetString();

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    private sealed class Supabase : HttpMessageHandler
    {
        public int Asked { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Asked++;
            Assert.Equal("https://supabase.test/auth/v1/token?grant_type=password", request.RequestUri!.ToString());
            Assert.Equal("publishable", Assert.Single(request.Headers.GetValues("apikey")));
            var sent = await request.Content!.ReadFromJsonAsync<JsonElement>(cancel);
            return sent.GetProperty("password").GetString() == "right"
                ? new(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = "t", user = new { email = sent.GetProperty("email").GetString() } }) }
                : new(HttpStatusCode.BadRequest) { Content = JsonContent.Create(new { error_code = "invalid_credentials" }) };
        }

        protected override void Dispose(bool disposing) { }
    }

    /// <summary>Hands out a fresh book each time, as the store does, so an edit that isn't saved leaves nothing behind.</summary>
    private sealed class Memory : ICatalogs
    {
        public CatalogBook Book { get; private set; } = new(new([], [], []), new([], []), [], 0);
        public List<DomainEvent> Happened { get; } = [];

        public Task<CatalogBook> Get(CancellationToken cancel) => Task.FromResult(Copy(Book, Book.Version));

        public Task Save(CatalogBook book, IReadOnlyList<DomainEvent> happened, CancellationToken cancel)
        {
            Book = Copy(book, book.Version + 1);
            Happened.AddRange(happened);
            return Task.CompletedTask;
        }

        private static CatalogBook Copy(CatalogBook b, int version) =>
            new(new(b.Issues.Types, b.Issues.Subtypes, b.Issues.Issues), new(b.Actions.Actions, b.Actions.Matches), b.Templates, version);
    }
}
