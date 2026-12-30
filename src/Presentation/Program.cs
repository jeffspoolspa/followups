using Acl.Ion;
using Application;
using Application.Catalogs;
using Application.FollowUps;
using Application.Ports;
using Infrastructure.Postgres;
using Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Presentation;
using Presentation.Office;
using Presentation.SignIn;
using Presentation.Technicians;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.Configuration;

builder.Services.AddSingleton(_ => FollowUpsDb.Options(settings.Needed("ConnectionStrings:Followups")));
builder.Services.AddSingleton<ICatalogs, CatalogStore>();
builder.Services.AddSingleton<IFollowUps, FollowUpStore>();
builder.Services.AddSingleton<IEvents, EventStore>();
builder.Services.AddSingleton<EditCatalog>();
builder.Services.AddSingleton<SubmitFollowUp>();
builder.Services.AddSingleton<ProposeActions>();
builder.Services.AddSingleton<RefreshProposedActions>();
builder.Services.AddSingleton<ReviewFollowUp>();
builder.Services.AddSingleton<EditEstimate>();
builder.Services.AddSingleton<SplitFollowUp>();
builder.Services.AddSingleton<IVisits>(_ => new IonVisits(Ionservice()));
builder.Services.AddSingleton<IPartsAndServices>(services => new IonItems(Ionservice(), services.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<FindPartsAndServices>();
builder.Services.AddSingleton<FindVisits>();
builder.Services.AddSingleton<LinkVisit>();
builder.Services.AddSingleton<ViewVisitLog>();
builder.Services.AddSingleton<AddNote>();
builder.Services.AddSingleton<PreviewFollowUp>();
builder.Services.AddSingleton<ImportCatalog>();
builder.Services.AddSingleton<ImportFollowUps>();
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
app.MapFormApi();

if (settings.GetValue("Migrate", true))
{
    await using var db = new FollowUpsDb(app.Services.GetRequiredService<DbContextOptions<FollowUpsDb>>());
    await db.Database.MigrateAsync();
}

app.Run();

HttpClient Ionservice() => new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
{
    BaseAddress = new(settings.Needed("Ion:Url")), Timeout = TimeSpan.FromSeconds(12),   // the office page waits 15
    DefaultRequestHeaders = { Authorization = new("Bearer", settings.Needed("Ion:Key")) },
};

/// <summary>Public so the tests can start the app.</summary>
public partial class Program;
