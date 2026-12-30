using System.Text.RegularExpressions;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Checks the links from one file of the repository to another one.</summary>
internal static partial class RelativeLinks
{
    public static IEnumerable<string> FindProblems(string root, MarkdownPage page, bool isReadAlone)
    {
        foreach (var link in page.Links.Where(link => !Absolute().IsMatch(link.Target)))
        {
            var problem = isReadAlone
                ? "this file is read without the repository, so the link must be absolute."
                : FindProblem(root, page, link.Target);
            if (problem is not null)
                yield return $"{page.Path}:{link.Line}: {link.Target}: {problem}";
        }
    }

    private static string? FindProblem(string root, MarkdownPage page, string link)
    {
        var parts = link.Split('#', 2);
        var target = page;
        if (parts[0].Length > 0)
        {
            var folder = Path.GetDirectoryName(Path.Combine(root, page.Path))!;
            var file = Path.GetFullPath(Path.Combine(folder, Uri.UnescapeDataString(parts[0])));
            if (Directory.Exists(file) && parts.Length == 1)
                return null;
            if (!File.Exists(file))
                return "the file does not exist.";
            if (Path.GetExtension(file) != ".md")
                return null;
            target = MarkdownPage.Parse(parts[0], File.ReadAllText(file).ReplaceLineEndings("\n"));
        }

        return parts.Length == 1 || target.Anchors.Contains(parts[1]) ? null : "the file has no heading for this anchor.";
    }

    [GeneratedRegex("^([A-Za-z][A-Za-z0-9+.-]*:|//)")]
    private static partial Regex Absolute();
}
