using System.Text;
using System.Text.Json;
using DragoAnt.Configuration.Expressions.Parsing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Checks the JSON blocks of a page and the expressions in their values.</summary>
internal static class SettingsCheck
{
    private static readonly ExpressionOptions Options = Assemblies.CreateOptionsWithAllExtensions();

    public static IEnumerable<string> FindProblems(MarkdownPage page)
    {
        var added = NamesInCode(page);
        return page.Blocks.Where(block => block.Language is "jsonc" or "json").SelectMany(block => FindProblems(block, added));
    }

    // A text in the code of the page can be the name of a function, a schema or a format.
    private static HashSet<string> NamesInCode(MarkdownPage page) =>
    [
        .. page.Blocks.Where(block => block.Language == "csharp")
            .SelectMany(block => CSharpSyntaxTree.ParseText(block.Text).GetRoot().DescendantTokens())
            .Where(token => token.IsKind(SyntaxKind.StringLiteralToken))
            .Select(token => token.ValueText),
    ];

    private static List<string> FindProblems(CodeBlock block, HashSet<string> added)
    {
        List<string> problems = [];
        var json = Encoding.UTF8.GetBytes(block.Text);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.String)
                    continue;
                var line = block.Line + json.AsSpan(0, (int)reader.TokenStartIndex).Count((byte)'\n');
                problems.AddRange(FindProblems(reader.GetString()!, added).Select(problem => $"{block.Page}:{line}: {problem}"));
            }
        }
        catch (JsonException error)
        {
            problems.Add($"{block.Page}:{block.Line + error.LineNumber}: the {block.Language} block is not valid: {error.Message}");
        }

        return problems;
    }

    private static IEnumerable<string> FindProblems(string value, HashSet<string> added)
    {
        if (!TemplateParser.NeedsParsing(value))
            return [];

        var result = TemplateParser.Parse(value);
        return result.Template is { } template
            ? FindProblems(template, added)
            : [$"the expression is wrong at position {result.Error!.Position}. {result.Error.Reason}"];
    }

    private static IEnumerable<string> FindProblems(Template template, HashSet<string> added)
    {
        foreach (var part in template.Parts.OfType<ExpressionPart>())
        {
            if (Options.Registry.TryGet(part.Name, out var function))
            {
                if (function.ArgumentCount is { } count && count != part.Arguments.Count)
                    yield return $"the function '{part.Name}' takes {count} arguments, not {part.Arguments.Count}.";
            }
            else if (!Names.ReadsKey(part.Name) && part.Name != Names.Preset && !part.Name.Split(':').All(added.Contains))
            {
                yield return $"no package has the function '{part.Name}', and no csharp block of the page names it.";
            }

            foreach (var (format, _) in part.Formats)
            {
                if (!Options.Registry.TryGetFormat(format, out _) && !added.Contains(format))
                    yield return $"the package has no format '{format}', and no csharp block of the page names it.";
            }

            var inside = part.Arguments.Append(part.Fallback).OfType<Argument>();
            foreach (var problem in inside.SelectMany(argument => FindProblems(argument.Value, added)))
                yield return problem;
        }
    }
}
