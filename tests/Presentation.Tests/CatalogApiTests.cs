using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.Events;
using Domain.FollowUps;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Presentation.SignIn;

namespace Presentation.Tests;

/// <summary>The API over its real routes, with the catalogs in memory and Supabase played by <see cref="Supabase"/>.</summary>
public class CatalogApiTests : IAsyncDisposable
{
    private const string Office = "pat@example.com", Technician = "tech@example.com", Newcomer = "new@techs.example.com";
    private readonly Memory _catalogs = new();
    private readonly FollowUpsInMemory _followUps = new();
    private readonly VisitsInMemory _visits = new();
    private readonly WorkOrdersInMemory _orders = new();
    private readonly ConversationsInMemory _conversations = new();
    private MessagesInMemory? _messages;
    private readonly Supabase _supabase = new();
    private readonly WebApplicationFactory<Program> _app;

    public CatalogApiTests() => _app = Start(Office);

    private WebApplicationFactory<Program> Start(string emails) => new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
    {
        host.UseSetting("Migrate", "false");
        host.UseSetting("Office:Emails", emails);
        host.UseSetting("Airtable:SyncKey", "sync-key");
        host.UseSetting("Technicians:Emails", $"{Technician}, @techs.example.com");
        host.UseSetting("Supabase:Url", "https://supabase.test");
        host.UseSetting("Supabase:PublishableKey", "publishable");
        host.ConfigureTestServices(services =>
        {
            services.AddSingleton<ICatalogs>(_catalogs);
            services.AddSingleton<IFollowUps>(_followUps);
            services.AddSingleton<IEvents>(_followUps);
            services.AddSingleton<IConversations>(_conversations);
            services.AddSingleton<IVisits>(_visits);
            services.AddSingleton<ITasks>(_visits);
            services.AddSingleton<IWorkOrders>(_orders);
            services.AddSingleton<IPartsAndServices>(new ItemsInMemory());
            services.AddSingleton<ICustomers>(new CustomersInMemory());
            if (_messages is not null) services.AddSingleton<IMessages>(_messages).AddSingleton<ITalk>(_messages);
            services.AddHttpClient<SupabaseAccounts>().ConfigurePrimaryHttpMessageHandler(() => _supabase);
        });
    });

    /// <summary>The stand-in's tokens are the emails they belong to.</summary>
    private HttpClient As(string? token)
    {
        var web = _app.CreateClient();
        if (token is not null) web.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return web;
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("expired", HttpStatusCode.Unauthorized)]
    [InlineData("unconfirmed", HttpStatusCode.Unauthorized)]
    [InlineData(Technician, HttpStatusCode.Forbidden)]
    [InlineData("PAT@example.com", HttpStatusCode.OK)]
    public async Task Only_the_office_list_can_read_or_save(string? token, HttpStatusCode expected)
    {
        Assert.Equal(expected, (await As(token).GetAsync("/api/catalog")).StatusCode);
        Assert.Equal(expected, (await As(token).PostAsJsonAsync("/api/catalog", new { version = 0, edits = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await As(token).GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task One_press_of_save_is_saved_together_under_who_did_it_and_comes_back()
    {
        var web = As(Office);
        var (type, subtype, issue, action, template, details) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(web, 0, new { kind = "template", id = template, name = "Clean", lines = new[] { new { item = " Clean ", quantity = 1, price = 50.25, taxed = true, listed = new { system = "ION", kind = "item", id = "7" } } } });
        var book = await Save(web, 1,
            new { kind = "type", id = type, name = "Equipment" },
            new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "details", id = details, name = "Clean", sections = new[] { new { about = "WhatsIncluded", text = "Acid wash\n\n Inspection " } } },
            new { kind = "issue", id = issue, subtypeId = subtype, name = "Calcium", needsAction = true, detailsId = details },
            new { kind = "action", id = action, name = "Clean", tool = "CreateEstimate", templateId = template },
            new { kind = "matches", issueId = issue, actionIds = new[] { action } });

        Assert.Equal(2, book.GetProperty("version").GetInt32());
        Assert.Equal(action, book.GetProperty("issues")[0].GetProperty("actionIds")[0].GetGuid());
        Assert.Equal(details, book.GetProperty("issues")[0].GetProperty("detailsId").GetGuid());
        Assert.Equal("""{"about":"WhatsIncluded","text":"Acid wash\nInspection"}""", book.GetProperty("details")[0].GetProperty("sections")[0].GetRawText());
        Assert.Equal(template, book.GetProperty("actions")[0].GetProperty("templateId").GetGuid());
        Assert.Equal(new Line("Clean", 1, 50.25m, true, new("ION", "item", "7")), Assert.Single(_catalogs.Book.Templates[0].Lines));
        Assert.All(_catalogs.Happened, e => Assert.Equal(Office, e.Stamp.By));
        Assert.Equal(7, _catalogs.Happened.Count);
    }

    [Fact]
    public async Task A_broken_rule_or_an_older_page_is_refused_with_why()
    {
        var web = As(Office);
        var unnamed = await web.PostAsJsonAsync("/api/catalog", new { version = 0, edits = new[] { new { kind = "type", id = Guid.NewGuid(), name = " " } } });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "It needs a name."), (unnamed.StatusCode, await Problem(unnamed)));
        var older = await web.PostAsJsonAsync("/api/catalog", new { version = 7, edits = new[] { new { kind = "type", id = Guid.NewGuid(), name = "Water" } } });
        Assert.Equal(HttpStatusCode.Conflict, older.StatusCode);
        Assert.Empty(_catalogs.Happened);
    }

    [Fact]
    public async Task Retired_rows_are_off_the_page()
    {
        var web = As(Office);
        var id = Guid.NewGuid();
        await Save(web, 0, new { kind = "action", id, name = "Return visit", tool = "CreateQualityControl" });
        var book = await Save(web, 1, new { kind = "action", id, name = "Return visit", tool = "CreateQualityControl", retired = true });
        Assert.Equal(0, book.GetProperty("actions").GetArrayLength());
        Assert.True(Assert.Single(_catalogs.Book.Actions.Actions).Retired);
    }

    private static async Task<JsonElement> Save(HttpClient web, int version, params object[] edits)
    {
        var answer = await web.PostAsJsonAsync("/api/catalog", new { version, edits });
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
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Assert.Equal("https://supabase.test/auth/v1/user", request.RequestUri!.ToString());
            Assert.Equal("publishable", Assert.Single(request.Headers.GetValues("apikey")));
            var email = request.Headers.Authorization!.Parameter!;
            return Task.FromResult(email == "expired"
                ? new HttpResponseMessage(HttpStatusCode.Forbidden)
                : new(HttpStatusCode.OK) { Content = JsonContent.Create(new { email, email_confirmed_at = email == "unconfirmed" ? null : "2026-01-01T00:00:00Z" }) });
        }

        protected override void Dispose(bool disposing) { }
    }

    /// <summary>Hands out a fresh book each time, as the store does, so an edit that isn't saved leaves nothing behind.</summary>
    private sealed class Memory : ICatalogs
    {
        public CatalogBook Book { get; private set; } = new(new([], [], [], []), new([], []), [], 0);
        public List<DomainEvent> Happened { get; } = [];

        public Task<CatalogBook> Get(CancellationToken cancel) => Task.FromResult(Copy(Book, Book.Version));

        public Task Save(CatalogBook book, IReadOnlyList<DomainEvent> happened, CancellationToken cancel)
        {
            Book = Copy(book, book.Version + 1);
            Happened.AddRange(happened);
            return Task.CompletedTask;
        }

        private static CatalogBook Copy(CatalogBook b, int version) =>
            new(new(b.Issues.Types, b.Issues.Subtypes, b.Issues.Issues, b.Issues.Details), new(b.Actions.Actions, b.Actions.Matches), b.Templates, version);
    }

    [Fact]
    public async Task The_office_adds_a_follow_up_and_reviews_it()
    {
        var web = As(Office);
        var (type, subtype, calcium, light, action) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(web, 0, new { kind = "type", id = type, name = "Equipment" }, new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" }, new { kind = "issue", id = light, subtypeId = subtype, name = "Light on" },
            new { kind = "action", id = action, name = "Clean", tool = "CreateEstimate", templateId = (Guid?)null },
            new { kind = "matches", issueId = calcium, actionIds = new[] { action } });

        var nobody = await web.PostAsJsonAsync("/api/follow-ups", new { customerId = " ", customerName = "", equipmentOff = false, issues = new[] { new { catalogIssueId = calcium, note = "" } } });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "A follow-up needs a customer."), (nobody.StatusCode, await Problem(nobody)));

        var added = await web.PostAsJsonAsync("/api/follow-ups", new { customerId = "7", customerName = " Pat ", equipmentOff = true,
            issues = new[] { new { catalogIssueId = calcium, note = "White flakes" }, new { catalogIssueId = light, note = "" } } });
        Assert.True(added.IsSuccessStatusCode, await added.Content.ReadAsStringAsync());
        var shown = await Only(web);
        Assert.Equal(("Pat", "ToReview", 0), (shown.GetProperty("customer").GetProperty("name").GetString(), shown.GetProperty("status").GetString(), shown.GetProperty("actions")[0].GetProperty("total").GetDecimal()));
        Assert.Equal(["Submitted", "Proposed Clean for Calcium"], shown.GetProperty("timeline").EnumerateArray().Select(e => e.GetProperty("said").GetString()));

        await Change(web, shown, HttpStatusCode.OK, new { kind = "estimate", actionId = shown.GetProperty("actions")[0].GetProperty("id").GetGuid(), lines = new[] { new { item = "Clean", quantity = 1, price = 50, taxed = false } } });
        var preview = await web.GetFromJsonAsync<JsonElement>($"/api/follow-ups/{shown.GetProperty("id").GetGuid()}/preview");
        var item = preview.GetProperty("page").GetProperty("groups")[0].GetProperty("items")[0];
        Assert.Equal(("Salt cell", "Calcium", 50), (item.GetProperty("name").GetString(), item.GetProperty("reported").GetString(), item.GetProperty("price").GetDecimal()));
        Assert.DoesNotContain("$", preview.GetProperty("email").GetProperty("html").GetString());
        Assert.DoesNotContain("White flakes", preview.ToString());
        await Change(web, shown, HttpStatusCode.Conflict, new { kind = "dismiss", issueId = shown.GetProperty("issues")[1].GetProperty("id").GetGuid() });
        shown = await Only(web);
        Assert.Equal(50, shown.GetProperty("actions")[0].GetProperty("total").GetDecimal());
        await Change(web, shown, HttpStatusCode.OK, new { kind = "correct", issueId = shown.GetProperty("issues")[1].GetProperty("id").GetGuid(), catalogIssueId = calcium });
        shown = await Only(web);
        Assert.Equal(2, shown.GetProperty("actions").GetArrayLength());
        await Change(web, shown, HttpStatusCode.UnprocessableEntity, new { kind = "note", text = " " });
        await Change(web, shown, HttpStatusCode.OK, new { kind = "note", text = "Left a voicemail" });
        shown = await Only(web);
        Assert.Equal((Office, "Left a voicemail"), (shown.GetProperty("notes")[0].GetProperty("by").GetString(), shown.GetProperty("notes")[0].GetProperty("text").GetString()));
        await Change(web, shown, HttpStatusCode.OK, new { kind = "split", issueIds = new[] { shown.GetProperty("issues")[1].GetProperty("id").GetGuid() } });
        Assert.Equal(2, (await web.GetFromJsonAsync<JsonElement>("/api/follow-ups")).GetArrayLength());
        Assert.Equal(HttpStatusCode.Forbidden, (await As(Technician).GetAsync("/api/follow-ups")).StatusCode);
    }

    [Fact]
    public async Task A_technician_reads_the_issues_and_submits_what_they_found_once()
    {
        var (office, web) = (As(Office), As(Technician));
        var (type, subtype, calcium) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(office, 0, new { kind = "type", id = type, name = "Equipment" }, new { kind = "type", id = Guid.NewGuid(), name = "Empty" },
            new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" }, new { kind = "subtype", id = Guid.NewGuid(), typeId = type, name = "Nothing yet" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" });

        var shown = (await web.GetFromJsonAsync<JsonElement>("/api/form/issues")).EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == type);
        Assert.Equal(calcium, Assert.Single(shown.GetProperty("subtypes").EnumerateArray().SelectMany(s => s.GetProperty("issues").EnumerateArray())).GetProperty("id").GetGuid());

        object Found(Guid id, Guid issue) => new { id, customerId = "7", customerName = "Pat", technician = "Alex Tech", equipmentOff = true,
            issues = new[] { new { catalogIssueId = issue, note = " White flakes ", photos = new[] { "alex/1.jpg" } } } };
        var id = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await web.PostAsJsonAsync("/api/form/follow-ups", Found(Guid.NewGuid(), calcium))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await web.PostAsJsonAsync("/api/form/follow-ups", Found(id, Guid.NewGuid()))).StatusCode);
        foreach (var _ in new[] { "sent", "sent again" })
        {
            var answer = await web.PostAsJsonAsync("/api/form/follow-ups", Found(id, calcium));
            Assert.True(answer.IsSuccessStatusCode, await answer.Content.ReadAsStringAsync());
            Assert.Equal(id, (await answer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        }

        var saved = await Only(office);
        Assert.Equal((id, "Alex Tech", true), (saved.GetProperty("id").GetGuid(), saved.GetProperty("technician").GetString(), saved.GetProperty("equipmentOff").GetBoolean()));
        Assert.Equal(("White flakes", "alex/1.jpg"), (saved.GetProperty("issues")[0].GetProperty("note").GetString(), saved.GetProperty("issues")[0].GetProperty("photos")[0].GetString()));
        Assert.Equal(Technician, saved.GetProperty("timeline")[0].GetProperty("by").GetString());
    }

    [Fact]
    public async Task Other_reaches_the_office_unlinked_and_the_office_links_it_or_adds_it()
    {
        var (office, web) = (As(Office), As(Technician));
        var (type, subtype, calcium) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(office, 0, new { kind = "type", id = type, name = "Equipment" }, new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" });
        object Other(string label, Guid? typeId = null, Guid? subtypeId = null) => new { catalogIssueId = (Guid?)null, typeId, subtypeId, label, note = "", photos = Array.Empty<string>() };
        Task<HttpResponseMessage> Send(params object[] issues) => web.PostAsJsonAsync("/api/form/follow-ups",
            new { id = Guid.CreateVersion7(), customerId = "7", customerName = "Pat", technician = "Alex", equipmentOff = false, issues });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Send(Other(" ", type))).StatusCode);
        Assert.True((await Send(Other("Cracked", type, subtype), Other("Loose", type), Other("Gate"))).IsSuccessStatusCode);

        async Task<JsonElement[]> Issues() => [.. (await Only(office)).GetProperty("issues").EnumerateArray()];
        Assert.Equal(["Salt cell", "Equipment", null], (await Issues()).Select(i => i.GetProperty("within").GetString()));
        Assert.All(await Issues(), i => Assert.True(i.GetProperty("needsLink").GetBoolean()));

        await Change(office, await Only(office), HttpStatusCode.OK, new { kind = "correct", issueId = (await Issues())[0].GetProperty("id").GetGuid(), catalogIssueId = calcium });
        await Change(office, await Only(office), HttpStatusCode.OK, new { kind = "add", issueId = (await Issues())[1].GetProperty("id").GetGuid(),
            made = new { type = new { id = (Guid?)type, name = "Equipment" }, subtype = new { id = (Guid?)null, name = "Heater" }, issue = "Loose panel" } });
        Assert.Equal([("Salt cell", "Calcium", false), ("Heater", "Loose panel", false), (null, "Gate", true)],
            (await Issues()).Select(i => (i.GetProperty("within").GetString(), i.GetProperty("name").GetString()!, i.GetProperty("needsLink").GetBoolean())));
        Assert.Contains("Linked Loose to Loose panel", (await Only(office)).GetProperty("timeline").ToString());
        Assert.Contains("Loose panel", (await web.GetFromJsonAsync<JsonElement>("/api/form/issues")).ToString());
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("stranger@example.com", HttpStatusCode.Forbidden)]
    [InlineData("x@techs.example.com.evil.test", HttpStatusCode.Forbidden)]
    [InlineData(Technician, HttpStatusCode.OK)]
    [InlineData(Newcomer, HttpStatusCode.OK)]
    [InlineData(Office, HttpStatusCode.OK)]
    public async Task The_form_is_for_technicians_and_the_office(string? token, HttpStatusCode expected)
    {
        Assert.Equal(expected, (await As(token).GetAsync("/api/form/issues")).StatusCode);
        if (token != Office) Assert.NotEqual(HttpStatusCode.OK, (await As(token).GetAsync("/api/follow-ups")).StatusCode);
    }

    [Fact]
    public async Task An_action_with_no_estimate_is_started_as_a_visit()
    {
        var web = As(Office);
        var (type, subtype, calcium, visit) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(web, 0, new { kind = "type", id = type, name = "Equipment" }, new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" }, new { kind = "action", id = visit, name = "Quality Control Visit", tool = "CreateQualityControl" },
            new { kind = "matches", issueId = calcium, actionIds = new[] { visit } });
        await web.PostAsJsonAsync("/api/follow-ups", new { customerId = "7", customerName = "Pat", equipmentOff = false, issues = new[] { new { catalogIssueId = calcium, note = "" } } });
        var shown = await Only(web);
        var actionId = shown.GetProperty("actions")[0].GetProperty("id").GetGuid();
        await Change(web, shown, HttpStatusCode.UnprocessableEntity, new { kind = "start", actionId, date = "2020-01-01", technicianId = "9", check = "Look" });
        await Change(web, shown, HttpStatusCode.OK, new { kind = "start", actionId, date = "2099-01-01", technicianId = "9", check = "Look" });
        shown = await Only(web);
        var action = shown.GetProperty("actions")[0];
        Assert.Equal(("77", "Alex"), (action.GetProperty("order").GetString(), action.GetProperty("started").GetProperty("technician").GetString()));
        Assert.True(shown.GetProperty("issues")[0].GetProperty("visited").GetBoolean());
        Assert.Contains(actionId, shown.GetProperty("timeline").EnumerateArray().Select(e => e.GetProperty("logOf")).Where(l => l.ValueKind == JsonValueKind.String).Select(l => l.GetGuid()));
        Assert.Equal("Salinity", (await web.GetFromJsonAsync<JsonElement>($"/api/follow-ups/{shown.GetProperty("id").GetGuid()}/visit-log?actionId={actionId}"))[0].GetProperty("readings")[0].GetProperty("label").GetString());
    }

    [Fact]
    public async Task A_task_note_is_read_edited_and_replaced_and_a_visit_is_moved()
    {
        var web = As(Office);
        var (type, subtype, calcium, light, note, move) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(web, 0, new { kind = "type", id = type, name = "Equipment" }, new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" }, new { kind = "issue", id = light, subtypeId = subtype, name = "Light" },
            new { kind = "action", id = note, name = "Change the note", tool = "UpdateTaskNotes" }, new { kind = "action", id = move, name = "Reschedule", tool = "RescheduleVisit" },
            new { kind = "matches", issueId = calcium, actionIds = new[] { note } }, new { kind = "matches", issueId = light, actionIds = new[] { move } });
        await web.PostAsJsonAsync("/api/follow-ups", new { customerId = "7", customerName = "Pat", equipmentOff = false, issues = new[] { new { catalogIssueId = calcium, note = "" }, new { catalogIssueId = light, note = "" } } });
        var shown = await Only(web);
        var at = $"/api/follow-ups/{shown.GetProperty("id").GetGuid()}";
        Guid Id(int n) => shown.GetProperty("actions")[n].GetProperty("id").GetGuid();
        Assert.Equal("UpdateTaskNotes", shown.GetProperty("actions")[0].GetProperty("tool").GetString());

        var task = Assert.Single((await web.GetFromJsonAsync<JsonElement>($"{at}/tasks")).EnumerateArray());
        Assert.Equal(("60", "Old"), (task.GetProperty("id").GetString(), task.GetProperty("note").GetString()));
        await Change(web, shown, HttpStatusCode.UnprocessableEntity, new { kind = "tasknote", actionId = Id(0), taskId = "60", was = "Older", note = "New" });
        await Change(web, shown, HttpStatusCode.OK, new { kind = "tasknote", actionId = Id(0), taskId = "60", was = "Old", note = "New" });
        shown = await Only(web);
        Assert.Equal(("New", "Fixed"), (_visits.Note, shown.GetProperty("issues")[0].GetProperty("resolution").GetString()));
        Assert.Contains("Started Change the note. New note: “New”. Old note: “Old”", shown.GetProperty("timeline").EnumerateArray().Select(e => e.GetProperty("said").GetString()));

        var visit = Assert.Single((await web.GetFromJsonAsync<JsonElement>($"{at}/visits-to-move")).EnumerateArray()).GetProperty("id").GetString();
        await Change(web, shown, HttpStatusCode.OK, new { kind = "move", actionId = Id(1), visitId = visit, date = "2099-01-01", technicianId = "9" });
        shown = await Only(web);
        Assert.Equal("Alex", shown.GetProperty("actions")[1].GetProperty("started").GetProperty("from").GetProperty("technician").GetString());
        Assert.Equal("pH", (await web.GetFromJsonAsync<JsonElement>($"{at}/visit-log?actionId={Id(1)}"))[0].GetProperty("readings")[0].GetProperty("label").GetString());
    }

    [Fact]
    public async Task An_action_must_say_its_tool() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await As(Office).PostAsJsonAsync("/api/catalog", new { version = 0, edits = new[] { new { kind = "action", id = Guid.NewGuid(), name = "Clean", needsEstimate = false } } })).StatusCode);

    [Fact]
    public async Task The_office_confirms_a_visit_and_opens_its_log()
    {
        var web = As(Office);
        var (type, subtype, calcium) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(web, 0, new { kind = "type", id = type, name = "Equipment" }, new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" });
        await web.PostAsJsonAsync("/api/follow-ups", new { customerId = "7", customerName = "Pat", equipmentOff = false, issues = new[] { new { catalogIssueId = calcium, note = "" } } });
        var shown = await Only(web);
        var at = $"/api/follow-ups/{shown.GetProperty("id").GetGuid()}";
        Assert.Equal(JsonValueKind.Null, shown.GetProperty("visit").ValueKind);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await web.GetAsync($"{at}/visit-log")).StatusCode);

        var found = Assert.Single((await web.GetFromJsonAsync<JsonElement>($"{at}/visits")).EnumerateArray());
        Assert.Equal(("55", "Alex", "Pool maintenance"), (found.GetProperty("id").GetString(), found.GetProperty("technician").GetString(), found.GetProperty("work").GetString()));
        await Change(web, shown, HttpStatusCode.UnprocessableEntity, new { kind = "visit", visitId = "made up" });
        await Change(web, shown, HttpStatusCode.OK, new { kind = "visit", visitId = "55" });
        shown = await Only(web);
        Assert.Equal("55", shown.GetProperty("visit").GetProperty("id").GetString());
        Assert.Contains("Linked the visit on", shown.GetProperty("timeline").ToString());
        Assert.Equal("pH", (await web.GetFromJsonAsync<JsonElement>($"{at}/visit-log"))[0].GetProperty("readings")[0].GetProperty("label").GetString());

        Assert.Equal(["Alex"], (await web.GetFromJsonAsync<JsonElement>("/api/technicians")).EnumerateArray().Select(t => t.GetProperty("name").GetString()));
        await Change(web, shown, HttpStatusCode.OK, new { kind = "internal", issueIds = new[] { shown.GetProperty("issues")[0].GetProperty("id").GetGuid() } });
        shown = await Only(web);
        Assert.True(shown.GetProperty("issues")[0].GetProperty("internal").GetBoolean());

        _visits.Down = true;
        var down = await web.GetAsync($"{at}/visits");
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "Visits can't be looked up right now. Try again in a minute."), (down.StatusCode, await Problem(down)));
        Assert.Equal(HttpStatusCode.OK, (await web.GetAsync("/api/follow-ups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await As(Technician).GetAsync($"{at}/visits")).StatusCode);
    }

    [Fact]
    public async Task Saving_an_estimate_brings_up_what_ION_has_and_the_office_links_it_or_adds_ours()
    {
        var web = As(Office);
        var (type, subtype, calcium, action) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(web, 0, new { kind = "type", id = type, name = "Equipment" }, new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" }, new { kind = "action", id = action, name = "Clean", tool = "CreateEstimate", templateId = (Guid?)null },
            new { kind = "matches", issueId = calcium, actionIds = new[] { action } });
        await web.PostAsJsonAsync("/api/follow-ups", new { customerId = "7", customerName = "Pat", equipmentOff = false, issues = new[] { new { catalogIssueId = calcium, note = "" } } });
        _orders.Has.Add(new(new("ION", "work order", "5"), DateOnly.FromDateTime(DateTime.UtcNow), WorkStage.Estimate, "Estimate", "Clean the cell", [], 50));

        var shown = await Only(web);
        var actionId = shown.GetProperty("actions")[0].GetProperty("id").GetGuid();
        JsonElement Its(string what) => shown.GetProperty("actions")[0].GetProperty(what);
        Assert.Equal(0, Its("possible").GetInt32());
        await Change(web, shown, HttpStatusCode.OK, new { kind = "estimate", actionId, lines = new[] { new { item = "Clean", quantity = 1, price = 50, taxed = false, listed = new { system = "ION", kind = "item", id = "7" } } } });
        shown = await Only(web);
        Assert.Equal(1, Its("possible").GetInt32());
        var found = Assert.Single((await web.GetFromJsonAsync<JsonElement>($"/api/follow-ups/{shown.GetProperty("id").GetGuid()}/actions/{actionId}/work-orders")).EnumerateArray());
        Assert.Equal(("5", "Estimate", true), (found.GetProperty("id").GetString(), found.GetProperty("stage").GetString(), found.GetProperty("possible").GetBoolean()));

        await Change(web, shown, HttpStatusCode.OK, new { kind = "order", actionId, orderId = "5" });
        shown = await Only(web);
        Assert.Equal(("5", true, 0), (Its("order").GetString(), Its("canUnlink").GetBoolean(), Its("possible").GetInt32()));
        await Change(web, shown, HttpStatusCode.OK, new { kind = "unlink", actionId });
        await Change(web, await Only(web), HttpStatusCode.UnprocessableEntity, new { kind = "addorder", actionId });
        await Change(web, await Only(web), HttpStatusCode.OK, new { kind = "nomatch", actionId });
        await Change(web, await Only(web), HttpStatusCode.OK, new { kind = "addorder", actionId });
        shown = await Only(web);
        Assert.Equal(("100", 1), (Its("order").GetString(), _orders.Made));
    }

    [Fact]
    public async Task A_work_order_ION_refused_after_the_approval_can_be_tried_again()
    {
        var web = As(Office);
        var (type, subtype, calcium, action, template) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var lines = new[] { new { item = "Clean", quantity = 1, price = 50, taxed = false, listed = new { system = "ION", kind = "item", id = "7" } } };
        await Save(web, 0, new { kind = "template", id = template, name = "Clean", lines });
        await Save(web, 1, new { kind = "type", id = type, name = "Equipment" }, new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" },
            new { kind = "action", id = action, name = "Clean", tool = "CreateEstimate", templateId = template }, new { kind = "matches", issueId = calcium, actionIds = new[] { action } });
        await web.PostAsJsonAsync("/api/follow-ups", new { customerId = "7", customerName = "Pat", equipmentOff = false, issues = new[] { new { catalogIssueId = calcium, note = "" } } });
        var shown = await Only(web);
        var actionId = shown.GetProperty("actions")[0].GetProperty("id").GetGuid();
        JsonElement Its(string what) => shown.GetProperty("actions")[0].GetProperty(what);

        _orders.Refuses = "No form";
        await Change(web, shown, HttpStatusCode.OK, new { kind = "phoned", actionId, approved = true });
        shown = await Only(web);
        Assert.Equal(("No form", null), (Its("notMade").GetString(), Its("order").GetString()));

        _orders.Refuses = null;
        await Change(web, shown, HttpStatusCode.OK, new { kind = "addorder", actionId });
        shown = await Only(web);
        Assert.Equal(("100", 1, WorkStage.Scheduled), (Its("order").GetString(), _orders.Made, _orders.LastStage));   // a work order, not an estimate
    }

    [Fact]
    public async Task A_line_picked_from_the_live_list_keeps_its_link()
    {
        var web = As(Office);
        Assert.Equal(0, (await web.GetFromJsonAsync<JsonElement>("/api/parts-and-services?words=p")).GetArrayLength());
        var found = (await web.GetFromJsonAsync<JsonElement>("/api/parts-and-services?words=pump%20basket"))[0];
        object Basket(object? listed) => new { kind = "template", id = Guid.NewGuid(), name = "Basket", lines = new[] {
            new { item = found.GetProperty("name"), quantity = 1, price = found.GetProperty("price"), taxed = true, listed } } };
        var typed = await web.PostAsJsonAsync("/api/catalog", new { version = 0, edits = new[] { Basket(null) } });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "Pick every line of Basket from the parts and services list first."), (typed.StatusCode, await Problem(typed)));
        await Save(web, 0, Basket(found.GetProperty("link")));
        var lines = (await web.GetFromJsonAsync<JsonElement>("/api/catalog")).GetProperty("templates")[0].GetProperty("lines");
        Assert.Equal("7", lines[0].GetProperty("listed").GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await As(Technician).GetAsync("/api/parts-and-services?words=pump")).StatusCode);
    }

    [Fact]
    public async Task The_customer_answers_on_their_link_without_signing_in()
    {
        _messages = new();
        var web = As(Office);
        var (type, subtype, calcium, dead, clean, diagnose, template) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(web, 0, new { kind = "template", id = template, name = "Clean", lines = new[] { new { item = "Clean", quantity = 1, price = 50, taxed = false, listed = new { system = "ION", kind = "item", id = "7" } } } });
        await Save(web, 1, new { kind = "type", id = type, name = "Equipment" }, new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" }, new { kind = "issue", id = dead, subtypeId = subtype, name = "Dead" },
            new { kind = "action", id = clean, name = "Clean", tool = "CreateEstimate", templateId = template }, new { kind = "action", id = diagnose, name = "Diagnose", tool = "CreateEstimate", templateId = template },
            new { kind = "matches", issueId = calcium, actionIds = new[] { clean } }, new { kind = "matches", issueId = dead, actionIds = new[] { diagnose } });
        await web.PostAsJsonAsync("/api/follow-ups", new { customerId = "7", customerName = "SAMPLE, PAT", equipmentOff = false,
            issues = new[] { new { catalogIssueId = calcium, note = "Private" }, new { catalogIssueId = dead, note = "" } } });
        var shown = await Only(web);
        var preview = await web.GetFromJsonAsync<JsonElement>($"/api/follow-ups/{shown.GetProperty("id").GetGuid()}/preview");
        Assert.Equal(("pat@example.com", "(912) 555-0142"), (preview.GetProperty("to").GetString(), preview.GetProperty("phone").GetString()));
        Assert.Contains("[their link]", preview.GetProperty("text").GetString());
        await Change(web, shown, HttpStatusCode.UnprocessableEntity, new { kind = "send", to = "not an address" });
        await Change(web, shown, HttpStatusCode.UnprocessableEntity, new { kind = "send", phone = "555-0142" });
        await Change(web, shown, HttpStatusCode.OK, new { kind = "send", to = " pat@example.com ", phone = "" });
        await Change(web, await Only(web), HttpStatusCode.UnprocessableEntity, new { kind = "send", to = "pat@example.com" });

        var link = $"/api/links/{Assert.Single(_messages.Links)}";
        await _app.Services.GetRequiredService<Application.FollowUps.CheckReplies>().Run();
        shown = await Only(web);
        Assert.True(shown.GetProperty("replied").GetBoolean());
        var at = $"/api/follow-ups/{shown.GetProperty("id").GetGuid()}";
        var talk = await web.GetFromJsonAsync<JsonElement>($"{at}/conversation");
        Assert.Equal(["Thursday?", null], talk.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString()));
        Assert.Equal("Missed", talk.GetProperty("messages")[1].GetProperty("call").GetProperty("how").GetString());
        Assert.Equal("Email", Assert.Single(talk.GetProperty("unread").EnumerateArray()).GetString());
        Assert.Equal("Text", Assert.Single(talk.GetProperty("new").EnumerateArray()).GetString());
        var seen = await web.PostAsJsonAsync($"{at}/conversation/seen", talk.GetProperty("upTo"));
        Assert.Equal(HttpStatusCode.OK, seen.StatusCode);
        Assert.False((await seen.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("replied").GetBoolean());
        Assert.Empty((await web.GetFromJsonAsync<JsonElement>($"{at}/conversation")).GetProperty("new").EnumerateArray());
        Assert.False((await Only(web)).GetProperty("replied").GetBoolean());
        var message = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await web.PostAsJsonAsync($"{at}/messages", new { id = message, byEmail = true, text = " Yes " })).StatusCode);
        Assert.Equal((message, Way.Email, "pat@example.com", "Yes"), Assert.Single(_messages.Wrote));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await web.PostAsJsonAsync($"{at}/messages", new { id = message, byEmail = false, text = "No phone" })).StatusCode);
        Assert.Contains("Emailed the customer", (await Only(web)).GetProperty("timeline").EnumerateArray().Select(e => e.GetProperty("said").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, (await As(Technician).GetAsync($"{at}/conversation")).StatusCode);

        var customer = As(null);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync("/api/links/guess")).StatusCode);
        var page = await customer.GetStringAsync(link);
        Assert.DoesNotContain("SAMPLE", page);
        Assert.DoesNotContain("Private", page);
        var ids = JsonDocument.Parse(page).RootElement.GetProperty("groups")[0].GetProperty("items").EnumerateArray().Select(i => i.GetProperty("actionId").GetGuid()).ToList();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await customer.PostAsJsonAsync(link, new { approved = new[] { ids[0] }, denied = Array.Empty<Guid>() })).StatusCode);
        var answered = await customer.PostAsJsonAsync(link, new { approved = new[] { ids[0] }, denied = new[] { ids[1] } });
        Assert.Equal(["Approved", "Denied"], (await answered.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("groups")[0].GetProperty("items").EnumerateArray().Select(i => i.GetProperty("answer").GetString()));

        shown = await Only(web);
        Assert.Equal("InProgress", shown.GetProperty("status").GetString());
        await Change(web, shown, HttpStatusCode.UnprocessableEntity, new { kind = "phoned", actionId = ids[0], approved = false });
        await Change(web, shown, HttpStatusCode.UnprocessableEntity, new { kind = "phoned", actionId = ids[1], approved = true });
        await Change(web, shown, HttpStatusCode.OK, new { kind = "reopen", issueId = shown.GetProperty("issues")[1].GetProperty("id").GetGuid() });
        await Change(web, await Only(web), HttpStatusCode.OK, new { kind = "phoned", actionId = ids[1], approved = true });
        Assert.True((await Only(web)).GetProperty("actions")[1].GetProperty("outcome").GetProperty("byPhone").GetBoolean());
    }

    [Fact]
    public async Task Nothing_is_sent_until_sending_is_set_up()
    {
        var web = As(Office);
        var (type, subtype, calcium) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Save(web, 0, new { kind = "type", id = type, name = "Equipment" }, new { kind = "subtype", id = subtype, typeId = type, name = "Salt cell" },
            new { kind = "issue", id = calcium, subtypeId = subtype, name = "Calcium" });
        await web.PostAsJsonAsync("/api/follow-ups", new { customerId = "7", customerName = "Pat", equipmentOff = false, issues = new[] { new { catalogIssueId = calcium, note = "" } } });
        var shown = await Only(web);
        var answer = await web.PostAsJsonAsync($"/api/follow-ups/{shown.GetProperty("id").GetGuid()}", new { version = shown.GetProperty("version").GetInt32(), change = new { kind = "send", to = "pat@example.com" } });
        Assert.Equal("Sending to customers isn't turned on yet.", await Problem(answer));
    }

    private sealed class CustomersInMemory : ICustomers
    {
        public Task<SendTo> ContactOf(Customer customer, CancellationToken cancel) => Task.FromResult(new SendTo("pat@example.com", "(912) 555-0142"));
    }

    private sealed class MessagesInMemory : IMessages, ITalk
    {
        public static readonly DateTimeOffset RepliedAt = new(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public List<(Guid Id, Way Way, string To, string Text)> Wrote { get; } = [];
        public Delivery Ends { get; set; } = Delivery.Taken;
        public Task<Talk> Read(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel) => Task.FromResult(new Talk(
            [new("t1", Way.Text, RepliedAt, true, "Thursday?", null, null), new("c1", Way.Call, RepliedAt, false, null, null, null, new(CallEnd.Missed, 20))], [Way.Email]));
        public Task<Reply?> LastReply(SendTo with, Way way, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel) => Task.FromResult<Reply?>(way == Way.Text ? new("t1", RepliedAt, null) : null);
        public Task<Reply?> EmailToAnswer(SendTo with, DateTimeOffset since, IReadOnlyCollection<Guid> ours, CancellationToken cancel) => Task.FromResult<Reply?>(null);
        public Task<Delivery> Write(Guid id, Way way, string to, string text, Reply? answers, CancellationToken cancel) { Wrote.Add((id, way, to, text)); return Task.FromResult(Ends); }

        public List<string> Links { get; } = [];
        public string? WhyNot(SendTo to) => null;
        public Task<Delivery> EmailNotice(Guid key, string email, Application.FollowUps.Notice notice, string linkKey, CancellationToken cancel) => Went(linkKey);
        public Task<Delivery> TextNotice(Guid key, string phone, Application.FollowUps.Notice notice, string linkKey, CancellationToken cancel) => Went(linkKey);
        private Task<Delivery> Went(string linkKey) { Links.Add(linkKey); return Task.FromResult(Delivery.Taken); }
        public Task TellOfficeNotSent(Guid key, Customer customer, SendTo to, CancellationToken cancel) => Task.CompletedTask;
    }

    private sealed class ItemsInMemory : IPartsAndServices
    {
        public Task<IReadOnlyList<ListedItem>> Find(string words, int most, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<ListedItem>>([new(new("ION", "item", "7"), words, "355667Z", 39.99m, true)]);
    }

    /// <summary>One visit, on the day it is asked about.</summary>
    private sealed class VisitsInMemory : IVisits, ITasks
    {
        public string Note { get; private set; } = "Old";

        Task<IReadOnlyList<ListedTask>> ITasks.Find(Customer customer, CancellationToken cancel) => Task.FromResult<IReadOnlyList<ListedTask>>([new(new("ION", "task", "60"), "Pool maintenance", "Monthly", "Sam", Note)]);
        public Task<Made> ReplaceNote(Guid key, Customer customer, TaskNoteInput change, CancellationToken cancel) { Note = change.Note; return Task.FromResult(new Made(change.Task, null)); }
        public Task<Made> Move(Guid key, Customer customer, RescheduleInput change, CancellationToken cancel) => Task.FromResult(new Made(change.Visit.Link, null));

        public bool Down { get; set; }

        public Task<IReadOnlyList<FoundVisit>> Find(Customer customer, DateOnly from, DateOnly to, CancellationToken cancel) =>
            Down ? throw new CantLookUp("Visits") : Task.FromResult<IReadOnlyList<FoundVisit>>([new(new(new("ION", "calendar entry", "55"), from.AddDays(3), "Alex"), "Pool maintenance")]);

        public Task<IReadOnlyList<VisitLog>> LogsOf(Customer customer, Visit visit, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<VisitLog>>([new("Pool", "Alex", new(9, 0), new(9, 30), null, "Added acid", [new("pH", "8")], [], [])]);

        public Task<IReadOnlyList<VisitLog>> LogsOf(Customer customer, LinkedRecord task, DateOnly day, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<VisitLog>>([new("Pool", "Alex", null, null, null, null, [new("Salinity", "3000")], [], [])]);

        public Task<IReadOnlyList<Person>> Technicians(CancellationToken cancel) => Task.FromResult<IReadOnlyList<Person>>([new(new("ION", "user", "9"), "Alex")]);

        public Task<Made> Schedule(Guid key, Customer customer, QualityControlInput visit, CancellationToken cancel) => Task.FromResult(new Made(new("ION", "task", "77"), null));
    }

    [Fact]
    public async Task A_file_brings_in_what_is_missing_and_running_it_twice_adds_nothing()
    {
        var web = As(Office);
        await Save(web, 0, new { kind = "type", id = Guid.NewGuid(), name = "equipment" });
        object File(string issue) => new
        {
            catalog = new
            {
                templates = new[] { new { name = "Clean", lines = new[] { new { item = "Clean", quantity = 1, price = 50, taxed = false, listed = new { system = "ION", kind = "item", id = "7" } } } } },
                actions = new[] { new { name = "Cell clean", needsEstimate = true, template = "Clean" } },
                issues = new[] { new { type = "Equipment", subtype = "Salt cell", name = "Calcium", actions = new[] { "Cell clean" } },
                    new { type = "Equipment", subtype = "Salt cell", name = "Old", actions = Array.Empty<string>() } },
            },
            followUps = new[] { new { id = Guid.Parse("019b0000-0000-7000-8000-000000000001"), customer = new { id = "7", name = "Pat" }, technician = "Alex", reportedAt = "2026-10-16T14:00:00Z",
                equipmentOff = false, issues = new[] { new { type = "Equipment", subtype = "Salt cell", name = issue, note = "White flakes" } },
                notes = new[] { new { by = "Sam", at = "2026-10-16T16:00:00Z", text = "Called" }, new { by = "Lee", at = "2026-10-17T16:00:00Z", text = "Approved" } } } },
        };
        async Task<string> Import(string issue, HttpStatusCode expected)
        {
            var answer = await web.PostAsJsonAsync("/api/import", File(issue));
            Assert.Equal(expected, answer.StatusCode);
            return await answer.Content.ReadAsStringAsync();
        }

        Assert.Contains("Rust isn't in the catalog", JsonDocument.Parse(await Import("Rust", HttpStatusCode.UnprocessableEntity)).RootElement.GetProperty("problem").GetString());
        Assert.Equal("""{"added":1,"already":0}""", await Import("Calcium", HttpStatusCode.OK));
        Assert.Equal("""{"added":0,"already":1}""", await Import("Calcium", HttpStatusCode.OK));

        var book = await web.GetFromJsonAsync<JsonElement>("/api/catalog");
        Assert.Equal((1, 1, 2, 1), (book.GetProperty("types").GetArrayLength(), book.GetProperty("subtypes").GetArrayLength(), book.GetProperty("issues").GetArrayLength(), book.GetProperty("actions").GetArrayLength()));
        var shown = await Only(web);
        Assert.Equal((new DateTimeOffset(2026, 10, 16, 14, 0, 0, TimeSpan.Zero), "Alex", 50), (shown.GetProperty("submittedAt").GetDateTimeOffset(), shown.GetProperty("technician").GetString(), shown.GetProperty("actions")[0].GetProperty("total").GetDecimal()));
        Assert.Equal(["Lee: Approved", "Sam: Called"], shown.GetProperty("notes").EnumerateArray().Select(n => $"{n.GetProperty("by").GetString()}: {n.GetProperty("text").GetString()}"));
        Assert.DoesNotContain("Called", shown.GetProperty("timeline").ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await As(Technician).PostAsJsonAsync("/api/import", File("Calcium"))).StatusCode);
    }

    [Fact]
    public async Task The_sync_adds_new_tickets_and_notes_and_leaves_the_offices_work_alone()
    {
        var office = As(Office);
        var sync = As(null);
        sync.DefaultRequestHeaders.Add("X-Sync-Key", "sync-key");
        object Ticket(int n, string? closed = null, params string[] notes) => new
        {
            id = Guid.Parse($"019b0000-0000-7000-8000-00000000000{n}"), customer = new { id = $"{n}", name = $"Pat {n}" }, technician = "Alex", reportedAt = $"2026-10-16T14:0{n}:00Z",
            equipmentOff = true, label = "Zero Chlorine", note = "None on arrival", photos = new[] { "a/b.jpg" },
            notes = notes.Select(t => new { by = "Sam", at = "2026-10-16T16:00:00Z", text = t }), closed,
        };
        async Task<string> Sync(params object[] tickets)
        {
            var answer = await sync.PostAsJsonAsync("/api/sync", tickets);
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            return await answer.Content.ReadAsStringAsync();
        }
        async Task<JsonElement> Shown(int n) => (await office.GetFromJsonAsync<JsonElement>("/api/follow-ups")).EnumerateArray().Single(f => f.GetProperty("customer").ToString().Contains($"Pat {n}"));
        string Status(JsonElement f) => f.GetProperty("issues")[0].GetProperty("status").GetString()!;

        Assert.Equal("""{"added":3,"changed":0,"problems":[]}""", await Sync(Ticket(1, null, "Called"), Ticket(2), Ticket(3), Ticket(4, "Done")));
        Assert.Equal("""{"added":0,"changed":0,"problems":[]}""", await Sync(Ticket(1, null, "Called"), Ticket(2), Ticket(3), Ticket(4, "Done")));
        Assert.Contains("Zero Chlorine", (await Shown(1)).ToString());

        Assert.Equal("""{"added":0,"changed":2,"problems":[]}""", await Sync(Ticket(1, null, "Approved", "Called"), Ticket(2, "Scheduled")));
        Assert.Equal(2, (await Shown(1)).GetProperty("notes").GetArrayLength());
        Assert.Equal(("ToReview", "InProgress"), (Status(await Shown(1)), Status(await Shown(2))));

        // Reopened here, it stays open however often the ticket comes again
        var second = await Shown(2);
        await Change(office, second, HttpStatusCode.OK, new { kind = "reopen", issueId = second.GetProperty("issues")[0].GetProperty("id").GetGuid() });
        Assert.Equal("""{"added":0,"changed":0,"problems":[]}""", await Sync(Ticket(2, "Scheduled")));
        Assert.Equal("ToReview", Status(await Shown(2)));

        await Sync(Ticket(3, "Done"));
        Assert.Contains(await _followUps.Resolved(9, default), f => f.Customer.Name == "Pat 3" && f.Issues[0].Resolution == Resolution.Fixed);
        Assert.Equal("""{"added":0,"changed":0,"problems":[]}""", await Sync(Ticket(3, "Done")));
    }

    [Fact]
    public async Task What_the_office_already_worked_on_only_gets_a_note_when_its_ticket_closes()
    {
        var id = Guid.CreateVersion7();
        var entry = new CatalogIssue(Guid.NewGuid(), Guid.NewGuid(), "Calcium");
        var worked = FollowUp.Submit(new("1", "Pat"), null, "Alex", false, [new(entry, "Flakes", [])], new("Alex", DateTimeOffset.UtcNow), id);
        var clean = new CatalogAction(Guid.NewGuid(), "Clean");
        worked.ProposeActions(new(new ActionCatalog([clean], [new(entry.Id, clean.Id, 0)])), new("Alex", DateTimeOffset.UtcNow));
        worked.EditEstimate(worked.Actions[0], [new("Clean", 1, 50, false)], new("Pat", DateTimeOffset.UtcNow));
        await _followUps.Save([worked], default);

        var sync = As(null);
        sync.DefaultRequestHeaders.Add("X-Sync-Key", "sync-key");
        await sync.PostAsJsonAsync("/api/sync", new[] { new { id, customer = new { id = "1", name = "Pat" }, technician = "Alex", reportedAt = DateTimeOffset.UtcNow, equipmentOff = false,
            label = "Equipment Issue", note = "Flakes", photos = Array.Empty<string>(), notes = Array.Empty<object>(), closed = "Done" } });
        var now = await _followUps.Get(id, default);
        Assert.Equal((IssueStatus.ToReview, "Marked Done in Airtable."), (now.Status, now.History.OfType<NoteAdded>().Single().Text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public async Task The_sync_needs_its_key_which_opens_nothing_else(string? key)
    {
        var web = As(null);
        if (key is not null) web.DefaultRequestHeaders.Add("X-Sync-Key", key);
        Assert.Equal(HttpStatusCode.Unauthorized, (await web.PostAsJsonAsync("/api/sync", Array.Empty<object>())).StatusCode);
        web.DefaultRequestHeaders.Remove("X-Sync-Key");
        web.DefaultRequestHeaders.Add("X-Sync-Key", "sync-key");
        Assert.Equal(HttpStatusCode.Unauthorized, (await web.GetAsync("/api/follow-ups")).StatusCode);
    }

    private static async Task<JsonElement> Only(HttpClient web) => Assert.Single((await web.GetFromJsonAsync<JsonElement>("/api/follow-ups")).EnumerateArray());

    private static async Task Change(HttpClient web, JsonElement shown, HttpStatusCode expected, object change)
    {
        var answer = await web.PostAsJsonAsync($"/api/follow-ups/{shown.GetProperty("id").GetGuid()}", new { version = shown.GetProperty("version").GetInt32(), change });
        Assert.True(answer.StatusCode == expected, $"{answer.StatusCode} {await answer.Content.ReadAsStringAsync()}");
    }

    [Fact]
    public async Task A_retired_type_leaves_the_page_with_its_subtypes()
    {
        var (web, type) = (As("pat@example.com"), Guid.NewGuid());
        await Save(web, 0, new { kind = "type", id = type, name = "Water" }, new { kind = "subtype", id = Guid.NewGuid(), typeId = type, name = "Green pool" });
        var book = await Save(web, 1, new { kind = "type", id = type, name = "Water", retired = true });
        Assert.Equal((0, 0), (book.GetProperty("types").GetArrayLength(), book.GetProperty("subtypes").GetArrayLength()));
    }
}
