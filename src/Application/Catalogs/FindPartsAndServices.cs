using Application.Ports;

namespace Application.Catalogs;

/// <summary>Looks for a part or service as the office types a line of an estimate or a template. Saves nothing.</summary>
public sealed class FindPartsAndServices(IPartsAndServices items)
{
    private const int FewestLetters = 2, Most = 20;

    public async Task<IReadOnlyList<ListedItem>> Run(string words, CancellationToken cancel = default) =>
        words.Trim().Length < FewestLetters ? [] : await items.Find(words, Most, cancel);
}
