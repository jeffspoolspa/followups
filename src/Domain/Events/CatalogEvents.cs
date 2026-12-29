using Domain.Catalogs;

namespace Domain.Events;

/// <summary>To a catalog, so in no follow-up's history. Starts RefreshProposedActions.</summary>
public sealed record CatalogChanged(CatalogEdit Edit, Stamp Stamp) : DomainEvent(Stamp);

/// <summary>Starts no refresh: estimates already filled in keep their lines.</summary>
public sealed record EstimateTemplateSaved(EstimateTemplate Template, Stamp Stamp) : DomainEvent(Stamp);
