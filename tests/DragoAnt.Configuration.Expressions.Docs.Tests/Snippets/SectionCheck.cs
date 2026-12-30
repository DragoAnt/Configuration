using System.Text.Json;
using System.Text.RegularExpressions;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Finds a setting of the package that a page shows at the root and not in the section of the package.</summary>
internal static partial class SectionCheck
{
    private static readonly string[] Settings = ["Vars", "Presets", "Preset", "GitBranch"];

    private static readonly JsonDocumentOptions Options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static IEnumerable<string> FindProblems(MarkdownPage page)
    {
        var json = page.Blocks.Where(block => block.Language is "json" or "jsonc").ToList();
        return FindProblems(page.Path, page.Text, line => json.Exists(block => IsInside(block, line)))
            .Concat(json.SelectMany(FindProblemsInJson));
    }

    public static IEnumerable<string> FindProblems(string path, string text) => FindProblems(path, text, _ => false);

    private static IEnumerable<string> FindProblems(string path, string text, Func<int, bool> isJson) =>
        from line in text.Split('\n').Select((content, index) => (Content: content, Number: index + 1))
        from match in RootKey().Matches(line.Content).Concat(isJson(line.Number) ? [] : RootName().Matches(line.Content))
        select $"{path}:{line.Number}: '{match.Value}' is not in the section of the package.";

    private static bool IsInside(CodeBlock block, int line) =>
        line >= block.Line && line < block.Line + block.Text.Split('\n').Length;

    // SettingsCheck reports a block that is not valid.
    private static List<string> FindProblemsInJson(CodeBlock block)
    {
        try
        {
            using var document = JsonDocument.Parse(block.Text, Options);
            return [.. KeysIn(document.RootElement, []).Where(IsAtRoot)
                .Select(key => $"{block.Page}:{block.Line}: '{string.Join(':', key)}' is not in the section of the package.")];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static IEnumerable<string[]> KeysIn(JsonElement element, string[] parent) =>
        element.ValueKind != JsonValueKind.Object ? [] : element.EnumerateObject().SelectMany(property =>
        {
            string[] key = [.. parent, .. property.Name.Split([":", "__"], StringSplitOptions.None)];
            return KeysIn(property.Value, key).Prepend(key);
        });

    private static bool IsAtRoot(string[] key) =>
        Settings.Contains(key[^1]) && (key.Length == 1 || !key[^2].EndsWith("Expressions", StringComparison.Ordinal));

    [GeneratedRegex(@"(?<![\w:])(Vars|Presets?|GitBranch)(:|__)[\w<]|\bPresets:[\w<>]+:(Vars|Preset|GitBranch)\b|DA_EXPRESSIONS\w*")]
    private static partial Regex RootKey();

    [GeneratedRegex(@"""(Vars|Presets?|GitBranch)""|--Preset\b|\bsection `(Vars|Presets)`")]
    private static partial Regex RootName();
}
