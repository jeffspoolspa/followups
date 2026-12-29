using Application.Catalogs;
using Application.Ports;
using Infrastructure.Postgres;
using Microsoft.EntityFrameworkCore;
using Presentation;
using Presentation.Office;
using Presentation.SignIn;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.Configuration;

builder.Services.AddSingleton(_ => FollowUpsDb.Options(settings.Needed("ConnectionStrings:Followups")));
builder.Services.AddSingleton<ICatalogs, CatalogStore>();
builder.Services.AddSingleton<EditCatalog>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOfficeStaff(settings);

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => "ok").AllowAnonymous();
app.MapCatalogApi();

if (settings.GetValue("Migrate", true))
{
    await using var db = new FollowUpsDb(app.Services.GetRequiredService<DbContextOptions<FollowUpsDb>>());
    await db.Database.MigrateAsync();
}

app.Run();

/// <summary>Public so the tests can start the app.</summary>
public partial class Program;
