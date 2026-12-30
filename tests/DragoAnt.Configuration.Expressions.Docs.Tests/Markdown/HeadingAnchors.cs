using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>The anchors that the toc extension of Python-Markdown gives to headings, with its default settings.</summary>
internal static partial class HeadingAnchors
{
    public static IReadOnlyList<string> Of(IEnumerable<string> headings)
    {
        List<string> anchors = [];
        foreach (var heading in headings)
            anchors.Add(MakeUnique(Slugify(PlainText(heading)), anchors));
        return anchors;
    }

    private static string Slugify(string text)
    {
        var ascii = string.Concat(text.Normalize(NormalizationForm.FormKD).Where(char.IsAscii));
        return Separators().Replace(Removed().Replace(ascii, "").Trim().ToLowerInvariant(), "-");
    }

    private static string MakeUnique(string anchor, List<string> used)
    {
        while (anchor.Length == 0 || used.Contains(anchor))
        {
            var counted = Counted().Match(anchor);
            anchor = counted.Success
                ? $"{counted.Groups["name"].Value}_{int.Parse(counted.Groups["count"].Value, CultureInfo.InvariantCulture) + 1}"
                : $"{anchor}_1";
        }

        return anchor;
    }

    private static string PlainText(string heading)
    {
        var text = new StringBuilder();
        var end = 0;
        foreach (Match code in InlineCode().Matches(heading))
        {
            text.Append(WithoutMarkup(heading[end..code.Index])).Append(code.Groups["code"].Value);
            end = code.Index + code.Length;
        }

        return text.Append(WithoutMarkup(heading[end..])).ToString();
    }

    private static string WithoutMarkup(string text) =>
        WebUtility.HtmlDecode(Tag().Replace(Emphasis().Replace(Link().Replace(text, "${text}"), "${text}"), ""));

    [GeneratedRegex(@"[^A-Za-z0-9_\s-]")]
    private static partial Regex Removed();

    [GeneratedRegex(@"[-\s]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@"^(?<name>.*)_(?<count>[0-9]+)$")]
    private static partial Regex Counted();

    [GeneratedRegex("`+(?<code>[^`]+)`+")]
    private static partial Regex InlineCode();

    [GeneratedRegex(@"!?\[(?<text>[^\]]*)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"(?<!\w)_(?<text>[^_]+)_(?!\w)")]
    private static partial Regex Emphasis();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();
}
