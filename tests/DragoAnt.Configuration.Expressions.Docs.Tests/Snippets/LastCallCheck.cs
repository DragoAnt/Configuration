using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Finds a C# block that adds a configuration source after the expressions and does not say that this is on purpose.</summary>
internal static class LastCallCheck
{
    public const string Mark = "// added later on purpose";

    private static readonly string[] Calls = ["AddExpressions", "AddConfigurationExpressions"];

    private static readonly string[] Sources =
    [
        "AddInMemoryCollection", "AddJsonFile", "AddJsonStream", "AddIniFile", "AddIniStream", "AddXmlFile", "AddXmlStream",
        "AddKeyPerFile", "AddUserSecrets", "AddEnvironmentVariables", "AddCommandLine", "AddConfiguration", "AddAzureKeyVault",
    ];

    private static readonly string[] Owners = ["Configuration", "Sources"];

    public static IEnumerable<string> FindProblems(CodeBlock block)
    {
        if (block.Text.Contains(Mark, StringComparison.Ordinal))
            return [];

        // The name of a call stands in the order of the calls, also in a chain.
        var names = CSharpSyntaxTree.ParseText(block.Text, Snippet.Language).GetRoot().DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Select(call => call.Expression)
            .OfType<MemberAccessExpressionSyntax>()
            .OrderBy(access => access.Name.SpanStart)
            .ToList();
        var last = names.FindLastIndex(access => Calls.Contains(NameOf(access)));
        return last < 0
            ? []
            : names.Skip(last + 1).Where(IsSource).Select(access =>
                $"{block.Page}:{block.Line + access.Name.GetLocation().GetLineSpan().StartLinePosition.Line}: {NameOf(access)} comes after "
                + $"the expressions. Move it before them, or write '{Mark}' and the reason above it.");
    }

    private static bool IsSource(MemberAccessExpressionSyntax access) =>
        Sources.Contains(NameOf(access))
        || (NameOf(access) == "Add" && access.Expression is MemberAccessExpressionSyntax owner && Owners.Contains(NameOf(owner)));

    private static string NameOf(MemberAccessExpressionSyntax access) => access.Name.Identifier.ValueText;
}
