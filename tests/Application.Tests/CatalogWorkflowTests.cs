using Application.Catalogs;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.Events;

namespace Application.Tests;

public class CatalogWorkflowTests
{
    private static readonly Stamp Office = new("office", DateTimeOffset.UnixEpoch);

    private sealed class Memory : ICatalogs
    {
        public CatalogBook Book { get; } = new(new([], [], []), new([], []), [], 3);
        public List<DomainEvent> Saved { get; } = [];
        public Task<CatalogBook> Get(CancellationToken cancel) => Task.FromResult(Book);
        public Task Save(CatalogBook book, DomainEvent happened, CancellationToken cancel)
        {
            Saved.Add(happened);
            return Task.CompletedTask;
        }
    }

    private readonly Memory _catalogs = new();

    [Fact]
    public async Task An_edit_is_saved_with_the_event_that_starts_the_refresh()
    {
        var edit = new SaveType(new(Guid.NewGuid(), "Equipment"));
        await new EditCatalog(_catalogs).Run(edit, 3, Office);
        Assert.Equal(edit, Assert.IsType<CatalogChanged>(Assert.Single(_catalogs.Saved)).Edit);
    }

    [Fact]
    public async Task A_template_is_saved_with_an_event_that_starts_nothing()
    {
        await new SaveEstimateTemplate(_catalogs).Run(new(Guid.NewGuid(), "Pump basket", [new("SPX1600M", 1, 34.99m)]), 3, Office);
        Assert.IsType<EstimateTemplateSaved>(Assert.Single(_catalogs.Saved));
    }

    [Fact]
    public async Task An_older_page_or_a_broken_rule_saves_nothing()
    {
        await Assert.ThrowsAsync<CatalogMoved>(() => new EditCatalog(_catalogs).Run(new SaveType(new(Guid.NewGuid(), "Water")), 2, Office));
        await Assert.ThrowsAsync<RuleBroken>(() => new EditCatalog(_catalogs).Run(new SaveType(new(Guid.NewGuid(), "")), 3, Office));
        Assert.Empty(_catalogs.Saved);
    }
}
