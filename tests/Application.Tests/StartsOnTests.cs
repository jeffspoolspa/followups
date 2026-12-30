using Application.FollowUps;
using Application.Ports;
using Domain;
using Domain.Catalogs;
using Domain.FollowUps;

namespace Application.Tests;

public class StartsOnTests
{
    private sealed class Fake(params Waiting[] waiting) : IEvents, IFollowUps, ICatalogs
    {
        public List<Guid> Done { get; } = [];
        public int Refreshed { get; private set; }
        public Task<IReadOnlyList<Waiting>> Waiting(IReadOnlyCollection<string> kinds, CancellationToken cancel) =>
            Task.FromResult<IReadOnlyList<Waiting>>([.. waiting.Where(w => kinds.Contains(w.Kind))]);
        public Task Handled(IReadOnlyCollection<Guid> events, CancellationToken cancel) { Done.AddRange(events); return Task.CompletedTask; }

        public Task<FollowUp> Get(Guid id, CancellationToken cancel) => throw new FollowUpMoved();
        public Task<FollowUp?> ByLink(string linkKey, CancellationToken cancel) => throw new NotSupportedException();
        public Task<IReadOnlySet<Guid>> Known(IReadOnlyCollection<Guid> ids, CancellationToken cancel) => throw new NotSupportedException();
        public Task<IReadOnlyList<FollowUp>> Open(CancellationToken cancel) { Refreshed++; return Task.FromResult<IReadOnlyList<FollowUp>>([]); }
        public Task<IReadOnlyList<FollowUp>> Resolved(int most, CancellationToken cancel) => throw new NotSupportedException();
        public Task Save(IReadOnlyList<FollowUp> followUps, CancellationToken cancel) => Task.CompletedTask;
        Task<CatalogBook> ICatalogs.Get(CancellationToken cancel) => Task.FromResult(new CatalogBook(new([], [], []), new([], []), [], 0));
        Task ICatalogs.Save(CatalogBook book, IReadOnlyList<Domain.Events.DomainEvent> happened, CancellationToken cancel) => throw new NotSupportedException();
    }

    [Fact]
    public async Task One_that_fails_stays_waiting_and_the_rest_go_on()
    {
        Waiting submitted = new(Guid.NewGuid(), "FollowUpSubmitted", Guid.NewGuid()), one = new(Guid.NewGuid(), "CatalogChanged", null), two = one with { Id = Guid.NewGuid() },
            later = new(Guid.NewGuid(), "ActionProposed", Guid.NewGuid());
        var fake = new Fake(submitted, one, two, later);
        using var starts = new StartsOn(fake, new(fake, fake, TimeProvider.System), new(fake, fake, TimeProvider.System), new(fake, fake, null!, TimeProvider.System), new(fake, null!, TimeProvider.System),
            new(fake, null!, TimeProvider.System), new(fake, null!, TimeProvider.System));
        await Assert.ThrowsAsync<AggregateException>(() => starts.Run());
        Assert.Equal([one.Id, two.Id], fake.Done);
        Assert.Equal(1, fake.Refreshed);
    }
}
