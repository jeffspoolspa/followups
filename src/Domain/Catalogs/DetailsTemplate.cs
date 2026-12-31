namespace Domain.Catalogs;

/// <summary>What the customer can open to read about an issue: the sections the office picked, in the order they are read. Many issues can use the same one.</summary>
public sealed record DetailsTemplate(Guid Id, string Name, IReadOnlyList<DetailsSection> Sections, bool Retired = false)
{
    internal void Check(IEnumerable<DetailsTemplate> all)
    {
        IssueCatalog.Named(Name, all.Where(t => t.Id != Id && !t.Retired).Select(t => t.Name), Retired);
        RuleBroken.Unless(Sections.Count > 0, "A template needs at least one section.");
        RuleBroken.Unless(Sections.All(s => s.Text.Length > 0), "Every section needs text. Remove the ones you don't need.");
        RuleBroken.Unless(Sections.DistinctBy(s => s.About).Count() == Sections.Count, "A template can have each section only once.");
    }
}

/// <param name="Text">
/// Each line is a paragraph, or one of these: "- a bullet", "1. a numbered step", "![caption](photo:id/800x600)" for a <see cref="DetailsPhoto"/>.
/// Inside a line, **bold**, _italic_ and [a link](https://…). A backslash keeps the next character as it is.
/// </param>
public sealed record DetailsSection(Section About, string Text)
{
    /// <summary>As it was typed, without blank lines and stray spaces.</summary>
    public string Text { get; } = string.Join('\n', Text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>The sections there are to pick from. The page has a title and a look for each.</summary>
public enum Section { WhyItMatters, WhatsIncluded, WhySeparate, HowOften }
