using Domain.Events;

namespace Domain.Tests;

public class EventTests
{
    [Fact]
    public void Event_ids_sort_in_the_order_they_were_made()
    {
        var ids = Enumerable.Range(0, 10_000).Select(_ => new CatalogChanged(new Domain.Catalogs.SetMatches(Guid.Empty, []), Make.Office).Id).ToList();
        Assert.Equal(ids.Order(), ids);
        Assert.Equal(ids.Select(i => i.ToString()).Order(StringComparer.Ordinal), ids.Select(i => i.ToString()));
        Assert.All(ids, id => Assert.Equal(7, id.Version));
    }
}
