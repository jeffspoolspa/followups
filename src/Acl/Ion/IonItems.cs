using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Ports;

namespace Acl.Ion;

/// <summary>Parts and services, from ionservice's item list. It has no search and answers with all of it, about 10,000 items, so the list is
/// kept a few minutes and searched here. ionservice reads it from ION once a day.</summary>
/// <param name="ionservice">Has its address and this app's key.</param>
public sealed class IonItems(HttpClient ionservice, TimeProvider clock) : IPartsAndServices, IDisposable
{
    private static readonly TimeSpan Kept = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _reading = new(1);
    private (IReadOnlyList<ListedItem> Items, IReadOnlyList<ListedItem> All, DateTimeOffset At)? _list;

    public async Task<IReadOnlyList<ListedItem>> Find(string words, int most, CancellationToken cancel)
    {
        var typed = words.Trim();
        var each = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [.. (await List(cancel)).Items.Where(i => each.All(word => Has(i.Name, word) || Has(i.Code, word)))
            .OrderBy(i => Starts(i.Code, typed) ? 0 : Starts(i.Name, typed) ? 1 : 2).ThenBy(i => i.Name.Length).ThenBy(i => i.Name, StringComparer.Ordinal).Take(most)];
    }

    /// <summary>Every item by its id, for its part number. ION has some twice, and an older one may have been picked.</summary>
    internal async Task<IReadOnlyDictionary<string, ListedItem>> ById(CancellationToken cancel) => (await List(cancel)).All.DistinctBy(i => i.Link.Id).ToDictionary(i => i.Link.Id);

    /// <summary>By part number, in any case, for a work order's lines, which have no item id.</summary>
    internal async Task<ILookup<string, ListedItem>> ByCode(CancellationToken cancel) => (await List(cancel)).Items.ToLookup(i => i.Code, StringComparer.OrdinalIgnoreCase);

    private static bool Has(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
    private static bool Starts(string text, string words) => text.StartsWith(words, StringComparison.OrdinalIgnoreCase);

    private async Task<(IReadOnlyList<ListedItem> Items, IReadOnlyList<ListedItem> All)> List(CancellationToken cancel)
    {
        await _reading.WaitAsync(cancel);
        try
        {
            if (_list is { } list && clock.GetUtcNow() - list.At < Kept) return (list.Items, list.All);
            var all = await Read(cancel);
            List<ListedItem> items = [.. all.GroupBy(i => i with { Link = null! }).Select(same => same.MaxBy(i => long.Parse(i.Link.Id, CultureInfo.InvariantCulture))!)];   // ION has some twice: the newest
            _list = (items, all, clock.GetUtcNow());
            return (items, all);
        }
        finally { _reading.Release(); }
    }

    private async Task<IReadOnlyList<ListedItem>> Read(CancellationToken cancel)
    {
        try
        {
            var page = await ionservice.GetFromJsonAsync<Page>("v2/items", cancel);
            return [.. (page?.Items ?? []).Select(row => row.Item).Where(i => i.WorkOrder && Text(i.Sku) is not null).Select(Listed)];
        }
        catch (Exception failed) when (failed is HttpRequestException or JsonException || (failed is TaskCanceledException && !cancel.IsCancellationRequested))
        {
            throw new CantLookUp("Parts and services", failed);
        }
    }

    private static ListedItem Listed(Item item) =>
        new(new("ION", "item", item.ItemId), Text(item.Description) is { } name ? Sentence(name) : Text(item.Sku)!, Text(item.Sku)!, item.Price is > 0 ? item.Price : null, item.Taxable);

    /// <summary>ION writes names all in capitals. Words with a digit stay as they are, because they are sizes and part numbers.</summary>
    internal static string Sentence(string name)
    {
        if (name != name.ToUpperInvariant()) return name;
        var words = string.Join(' ', name.Split(' ').Select(word => word.Any(char.IsDigit) ? word : word.ToLowerInvariant()));
        return char.ToUpperInvariant(words[0]) + words[1..];
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public void Dispose() => _reading.Dispose();

    // ---- ionservice's words ----------------------------------------------------------------------------------------

    private sealed record Page(IReadOnlyList<Row> Items);
    private sealed record Row(Item Item);

    /// <param name="WorkOrder">It can go on a work order.</param>
    private sealed record Item(string ItemId, string? Sku, string? Description, decimal? Price, bool Taxable, bool WorkOrder);
}
