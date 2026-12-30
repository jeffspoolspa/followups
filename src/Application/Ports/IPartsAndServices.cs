using Domain;

namespace Application.Ports;

/// <summary>The live list of what can go on a work order, in the system that makes them. Nothing it returns is saved but the item someone picks.</summary>
public interface IPartsAndServices
{
    /// <summary>The items with every one of the words, closest first. Throws <see cref="CantLookUp"/> if that system doesn't answer.</summary>
    Task<IReadOnlyList<ListedItem>> Find(string words, int most, CancellationToken cancel);
}

/// <param name="Code">Its part number or short name, which tells two items with one name apart.</param>
/// <param name="Price">Null when the list has none.</param>
public sealed record ListedItem(LinkedRecord Link, string Name, string Code, decimal? Price, bool Taxed);
