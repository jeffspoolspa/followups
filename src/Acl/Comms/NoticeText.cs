using System.Globalization;
using Application.FollowUps;
using Stubble.Core.Builders;

namespace Acl.Comms;

/// <summary>The text a follow-up goes out as. It names no customer, item or price: those are on the page its link opens.</summary>
public static class NoticeText
{
    // notice.txt is the wording. Keep it to plain characters: one curly quote or emoji more than doubles what a text costs
    private static readonly string Template = Read();

    /// <param name="link">The customer's own page.</param>
    public static string For(Notice notice, string link) => new StubbleBuilder().Build().Render(Template, new Dictionary<string, object?>
    {
        ["visit_date"] = notice.VisitDate.ToString("MMMM d", CultureInfo.InvariantCulture),
        ["review_url"] = link,
    }).Trim();

    private static string Read()
    {
        using var file = new StreamReader(typeof(NoticeText).Assembly.GetManifestResourceStream("notice.txt")!);
        return file.ReadToEnd();
    }
}
