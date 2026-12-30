using System.Text.RegularExpressions;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>A code block; the line is the one of its first line of code, and an empty reason means that it is missing.</summary>
internal sealed record CodeBlock(string Page, int Line, string Language, string Text, string? NoRunReason);

internal sealed record PageLink(int Line, string Target);

/// <summary>The parts of a Markdown file that the tests check.</summary>
internal sealed partial class MarkdownPage
{
    private readonly List<CodeBlock> _blocks = [];
    private readonly List<PageLink> _links = [];

    private MarkdownPage(string path, string text) => (Path, Text) = (path, text);

    public string Path { get; }

    public string Text { get; }

    public IReadOnlyList<CodeBlock> Blocks => _blocks;

    public IReadOnlyList<PageLink> Links => _links;

    public IReadOnlyList<string> Anchors { get; private set; } = [];

    public static MarkdownPage Parse(string path, string text)
    {
        var page = new MarkdownPage(path, text);
        var lines = text.Split('\n');
        List<string> headings = [];
        for (var index = 0; index < lines.Length; index++)
        {
            if (Fence().Match(lines[index]) is { Success: true } fence)
            {
                index = page.AddBlock(lines, index, fence);
                continue;
            }

            if (Heading().Match(lines[index]) is { Success: true } heading)
                headings.Add(heading.Groups["text"].Value);
            page.AddLinks(lines[index], index + 1);
        }

        page.Anchors = HeadingAnchors.Of(headings);
        return page;
    }

    private int AddBlock(string[] lines, int start, Match fence)
    {
        var (indent, mark) = (fence.Groups["indent"].Length, fence.Groups["mark"].Value);
        var end = start + 1;
        while (end < lines.Length && !IsEnd(lines[end], mark))
            end++;

        var code = lines[(start + 1)..end].Select(line => line[Math.Min(indent, line.Length - line.TrimStart().Length)..]);
        _blocks.Add(new(Path, start + 2, fence.Groups["language"].Value, string.Join('\n', code), FindReason(lines, start)));
        return end;
    }

    private static bool IsEnd(string line, string mark)
    {
        var text = line.Trim();
        return text.Length >= mark.Length && text.All(character => character == mark[0]);
    }

    private static string? FindReason(string[] lines, int start)
    {
        var above = start - 1;
        while (above >= 0 && string.IsNullOrWhiteSpace(lines[above]))
            above--;
        return above >= 0 && NoRun().Match(lines[above]) is { Success: true } comment ? comment.Groups["reason"].Value : null;
    }

    private void AddLinks(string line, int number)
    {
        var text = InlineCode().Replace(line, "");
        foreach (var match in InlineLink().Matches(text).Concat(LinkDefinition().Matches(text)).Concat(HtmlLink().Matches(text)))
            _links.Add(new(number, match.Groups["target"].Value));
    }

    [GeneratedRegex(@"^(?<indent>\s*)(?<mark>`{3,}|~{3,})\s*(?<language>[^\s`{]*)[^`]*$")]
    private static partial Regex Fence();

    [GeneratedRegex(@"^ {0,3}#{1,6}\s+(?<text>.*?)(\s+#+)?\s*$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^\s*<!--\s*no-run\b:?\s*(?<reason>.*?)\s*-->\s*$")]
    private static partial Regex NoRun();

    [GeneratedRegex(@"(?<ticks>`+)(?!`).*?(?<!`)\k<ticks>(?!`)")]
    private static partial Regex InlineCode();

    [GeneratedRegex(@"\]\(\s*<?(?<target>[^)\s>]+)>?(\s+""[^""]*"")?\s*\)")]
    private static partial Regex InlineLink();

    [GeneratedRegex(@"^ {0,3}\[[^\]]+\]:\s*<?(?<target>[^\s>]+)")]
    private static partial Regex LinkDefinition();

    [GeneratedRegex(@"\b(href|src)\s*=\s*""(?<target>[^""]+)""")]
    private static partial Regex HtmlLink();
}
