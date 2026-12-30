using System.Globalization;
using System.Text.RegularExpressions;
using Application.FollowUps;
using Stubble.Core.Builders;

namespace Infrastructure.Email;

/// <summary>The email a follow-up goes out as.</summary>
public sealed record NoticeEmail(string Subject, string Html)
{
    // notice.html is Carter's wording and layout. Change them there.
    private static readonly string Template = Read();

    /// <param name="link">The customer's own page.</param>
    public static NoticeEmail For(Notice notice, string link)
    {
        var html = new StubbleBuilder().Build().Render(Template, new Dictionary<string, object?>
        {
            ["first_name"] = notice.FirstName ?? "there",
            ["visit_date"] = notice.VisitDate.ToString("MMMM d", CultureInfo.InvariantCulture),
            ["technician"] = notice.Technician,
            ["review_url"] = link,
            ["groups"] = notice.Groups.Select((g, at) => new Dictionary<string, object?>
            {
                ["first"] = at == 0,
                ["type"] = g.Type,
                ["items"] = g.Items.Select((i, n) => Row(i, n == 0)).ToList(),
            }).ToList(),
        });
        return new(Regex.Match(html, "<title>(.*?)</title>").Groups[1].Value, html);
    }

    /// <summary>Every name is set, because an item without one would show its group's.</summary>
    private static Dictionary<string, object?> Row(Notice.Item item, bool first) => new()
    {
        ["first"] = first,
        ["name"] = item.Name,
        ["reported"] = item.Reported,
        ["next_step"] = item.NextStep,
        ["price"] = item.Price is { } price ? price.ToString("$#,0.00", CultureInfo.InvariantCulture) + (item.Taxed ? " plus tax" : "") : null,
        ["details"] = null,
    };

    private static string Read()
    {
        using var file = new StreamReader(typeof(NoticeEmail).Assembly.GetManifestResourceStream("notice.html")!);
        return file.ReadToEnd();
    }
}
