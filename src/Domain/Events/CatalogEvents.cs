using Domain.Catalogs;

namespace Domain.Events;

/// <summary>To a catalog, so in no follow-up's history. Starts RefreshProposedActions.</summary>
public sealed record CatalogChanged(CatalogEdit Edit, Stamp Stamp) : DomainEvent(Stamp);
