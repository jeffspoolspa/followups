namespace Domain.Catalogs;

/// <param name="Item">A part number or a service.</param>
/// <param name="Price">Dollars for each one.</param>
/// <param name="Taxed">Parts are, services such as a salt cell clean are not.</param>
/// <param name="Listed">The item it was picked from in the system that makes the work order. Null when it was typed by hand.</param>
public sealed record Line(string Item, int Quantity, decimal Price, bool Taxed, LinkedRecord? Listed = null)
{
    internal static void Check(IReadOnlyList<Line> lines)
    {
        foreach (var line in lines)
        {
            RuleBroken.Unless(!string.IsNullOrWhiteSpace(line.Item), "Every line needs an item.");
            RuleBroken.Unless(line.Quantity > 0, $"The quantity of {line.Item} must be at least 1.");
            RuleBroken.Unless(line.Price >= 0, $"The price of {line.Item} can't be below zero.");
            RuleBroken.Unless(decimal.Round(line.Price, 2) == line.Price, $"The price of {line.Item} can't have part of a cent.");
        }
    }
}
