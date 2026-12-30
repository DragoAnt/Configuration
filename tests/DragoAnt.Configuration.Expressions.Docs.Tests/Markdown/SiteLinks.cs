using System.Text.RegularExpressions;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Checks the links to the documentation site against the pages that the site is built from.</summary>
internal sealed partial class SiteLinks(IReadOnlyDictionary<string, MarkdownPage> pages)
{
    public const string Site = "https://dragoant.github.io/Configuration/";

    public IEnumerable<string> FindProblems(string path, string text)
    {
        var lines = text.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            foreach (var link in Link().Matches(lines[index]).Select(match => match.Value.TrimEnd('.', ',', ';', ':', '!', '?')))
            {
                if (FindProblem(link) is { } problem)
                    yield return $"{path}:{index + 1}: {link}: {problem}";
            }
        }
    }

    /// <summary>True for a link to an existing section, and not only to a page.</summary>
    public bool IsToSection(string link) =>
        link.StartsWith(Site, StringComparison.Ordinal)
        && link.Split('#') is [_, { Length: > 0 }]
        && FindProblem(link) is null;

    private string? FindProblem(string link)
    {
        var parts = link[Site.Length..].Split('#', 2);
        var address = parts[0];
        if (address.Length > 0 && !address.EndsWith('/'))
            return "the address of a page ends with '/'.";

        if (FindPage(address.TrimEnd('/')) is not { } page)
            return "the page does not exist.";

        // The start of the links in Errors.cs has an empty anchor.
        return parts.Length == 1 || parts[1].Length == 0 || page.Anchors.Contains(parts[1])
            ? null
            : $"{page.Path} has no heading for this anchor.";
    }

    // MkDocs makes the home page from README.md.
    private MarkdownPage? FindPage(string address) => address.Length == 0
        ? pages.GetValueOrDefault("README.md")
        : pages.GetValueOrDefault($"{address}.md") ?? pages.GetValueOrDefault($"{address}/index.md");

    [GeneratedRegex(@"https://dragoant\.github\.io/Configuration/[^\s""'`<>(){}|\\\]]*")]
    private static partial Regex Link();
}
