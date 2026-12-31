using Acl.Comms;
using Acl.Ion;
using Application;
using Application.Catalogs;
using Application.FollowUps;
using Application.Ports;
using Infrastructure.Postgres;
using Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Presentation;
using Presentation.Customers;
using Presentation.Office;
using Presentation.SignIn;
using Presentation.Technicians;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.Configuration;

builder.Services.AddSingleton(_ => FollowUpsDb.Options(settings.Needed("ConnectionStrings:Followups")));
builder.Services.AddSingleton<ICatalogs, CatalogStore>();
builder.Services.AddSingleton<IFollowUps, FollowUpStore>();
builder.Services.AddSingleton<IEvents, EventStore>();
builder.Services.AddSingleton<IConversations, ConversationStore>();
builder.Services.AddSingleton<IDetailsPhotos, DetailsPhotoStore>();
builder.Services.AddSingleton<EditCatalog>();
builder.Services.AddSingleton<AddDetailsPhoto>();
builder.Services.AddSingleton<SubmitFollowUp>();
builder.Services.AddSingleton<ProposeActions>();
builder.Services.AddSingleton<RefreshProposedActions>();
builder.Services.AddSingleton<ReviewFollowUp>();
builder.Services.AddSingleton<AddIssueToCatalog>();
builder.Services.AddSingleton<EditEstimate>();
builder.Services.AddSingleton<SplitFollowUp>();
builder.Services.AddSingleton<IVisits>(_ => new IonVisits(Ionservice(), Ionservice(120)));
builder.Services.AddSingleton<ITasks>(services => new IonTasks(Ionservice(), Ionservice(120), services.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton(services => new IonItems(Ionservice(), services.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<IPartsAndServices>(services => services.GetRequiredService<IonItems>());
builder.Services.AddSingleton<IWorkOrders>(services => new IonWorkOrders(Ionservice(), Ionservice(120), services.GetRequiredService<IonItems>()));
builder.Services.AddSingleton<CheckWorkOrders>();
builder.Services.AddSingleton<CheckSentEstimates>();
builder.Services.AddSingleton<FindWorkOrders>();
builder.Services.AddSingleton<LinkWorkOrder>();
builder.Services.AddSingleton<CarryOutActions>();
builder.Services.AddSingleton<FindPartsAndServices>();
builder.Services.AddSingleton<FindVisits>();
builder.Services.AddSingleton<LinkVisit>();
builder.Services.AddSingleton<ViewVisitLog>();
builder.Services.AddSingleton<FindTasks>();
builder.Services.AddSingleton<FindVisitsToMove>();
builder.Services.AddSingleton<StartAction>();
builder.Services.AddSingleton<AddNote>();
builder.Services.AddSingleton<PreviewFollowUp>();
builder.Services.AddSingleton<ICustomers>(_ => new IonCustomers(Ionservice()));
builder.Services.AddSingleton(_ => Messages());
builder.Services.AddSingleton(_ => Talk());
builder.Services.AddSingleton<CheckReplies>();
builder.Services.AddSingleton<ReadConversation>();
builder.Services.AddSingleton<SeeReplies>();
builder.Services.AddSingleton<WriteMessage>();
builder.Services.AddSingleton<SendToCustomer>();
builder.Services.AddSingleton<NotifyCustomer>();
builder.Services.AddSingleton<OpenLink>();
builder.Services.AddSingleton<RecordOutcome>();
builder.Services.AddSingleton<ImportCatalog>();
builder.Services.AddSingleton<ImportFollowUps>();
builder.Services.AddSingleton<SyncTickets>();
builder.Services.AddSingleton<StartsOn>();
builder.Services.AddSingleton<EventWorker>();
builder.Services.AddHostedService(services => services.GetRequiredService<EventWorker>());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOfficeStaff(settings);

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => "ok").AllowAnonymous();
app.MapCatalogApi();
app.MapFollowUpApi();
app.MapImportApi();
app.MapSyncApi(settings["Airtable:SyncKey"]);
app.MapFormApi();
app.MapCustomerApi();

if (settings.GetValue("Migrate", true))
{
    await using var db = new FollowUpsDb(app.Services.GetRequiredService<DbContextOptions<FollowUpsDb>>());
    await db.Database.MigrateAsync();
}

app.Run();

// Nothing goes to a customer until all of these are set
IMessages Messages() => settings["Comms:Url"] is { Length: > 0 } url && settings["Comms:Key"] is { Length: > 0 } key
    && settings["Comms:Office"] is { Length: > 0 } office && settings["Comms:Pages"] is { Length: > 0 } pages
    ? new CommsMessages(Commsservice(url, key), new(pages), office, (settings["Comms:OnlyTo"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    : new SendingOff();

ITalk Talk() => settings["Comms:Url"] is { Length: > 0 } url && settings["Comms:Key"] is { Length: > 0 } key ? new CommsTalk(Commsservice(url, key)) : new SendingOff();

HttpClient Commsservice(string url, string key) => new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
{
    BaseAddress = new(url), Timeout = TimeSpan.FromSeconds(10), DefaultRequestHeaders = { Authorization = new("Bearer", key) },
};

HttpClient Ionservice(int seconds = 12) => new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
{
    BaseAddress = new(settings.Needed("Ion:Url")), Timeout = TimeSpan.FromSeconds(seconds),   // the office page waits 15
    DefaultRequestHeaders = { Authorization = new("Bearer", settings.Needed("Ion:Key")) },
};

/// <summary>Public so the tests can start the app.</summary>
public partial class Program;
