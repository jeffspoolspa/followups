using System.Net;
using System.Text.RegularExpressions;

namespace Acl.Comms;

/// <summary>What someone wrote in an email, without the earlier ones it quotes.</summary>
public static partial class EmailWords
{
    public static string? In(string? text, string? html)
    {
        var all = (string.IsNullOrWhiteSpace(text) ? Plain(html) : text)?.ReplaceLineEndings("\n").Trim();
        if (string.IsNullOrEmpty(all)) return null;
        var quoted = Quoted().Match(all);
        var own = quoted.Success ? all[..quoted.Index].Trim() : all;
        return own.Length > 0 ? own : all;   // nothing but a quote is better shown than hidden
    }

    private static string? Plain(string? html)
    {
        if (html is null) return null;
        var words = Breaks().Replace(Tidy().Replace(Hidden().Replace(html, ""), " "), "\n");
        return Gaps().Replace(WebUtility.HtmlDecode(Tags().Replace(words, "")).Replace('\u00a0', ' '), "\n");
    }

    /// <summary>Where the mail apps start quoting: "On … wrote:", which can wrap onto a second line, Outlook's block, or lines that start with ">".</summary>
    [GeneratedRegex(@"^[> ]*On [^\n]*\d[^\n]*(\n[^\n]*)?wrote:[ ]*$|^-{2,} ?Original Message ?-{2,}|^_{10,}\s*\nFrom: |^From: [^\n]+\n(Sent|Date): |^>", RegexOptions.Multiline | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Quoted();

    /// <summary>What a mail app doesn't show, such as the line that is only for the inbox list.</summary>
    [GeneratedRegex(@"<(style|script|head|blockquote)\b.*?</\1\s*>|<(\w+)\b[^>]*\bdisplay:\s*none[^>]*>.*?</\2\s*>|<!--.*?-->", RegexOptions.Singleline | RegexOptions.IgnoreCase, 1000)]
    private static partial Regex Hidden();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Tidy();

    [GeneratedRegex(@"<br\b[^>]*>|</(p|div|tr|li|h[1-6])\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex Breaks();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"[ \t]*\n\s*")]
    private static partial Regex Gaps();
}
