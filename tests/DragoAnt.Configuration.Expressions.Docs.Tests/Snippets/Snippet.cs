using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>A C# block of a page as a program, compiled against the assemblies of this build.</summary>
internal sealed class Snippet
{
    // C# 14 is the version of the oldest SDK that builds for net10.0.
    internal static readonly CSharpParseOptions Language = new(LanguageVersion.CSharp14);

    internal static readonly Lazy<MetadataReference[]> References = new(() =>
        [.. Assemblies.All.Select(file => MetadataReference.CreateFromFile(file))]);

    private static readonly string[] ConsoleUsings =
    [
        "System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading",
        "System.Threading.Tasks",
    ];

    private static readonly string[] WebUsings =
    [
        "System.Net.Http.Json", "Microsoft.AspNetCore.Builder", "Microsoft.AspNetCore.Hosting", "Microsoft.AspNetCore.Http",
        "Microsoft.AspNetCore.Routing", "Microsoft.Extensions.Configuration", "Microsoft.Extensions.DependencyInjection",
        "Microsoft.Extensions.Hosting", "Microsoft.Extensions.Logging",
    ];

    private readonly CodeBlock _block;
    private readonly SyntaxNode _root;
    private readonly CSharpCompilation _compilation;

    public Snippet(CodeBlock block, string name)
    {
        _block = block;
        var tree = CSharpSyntaxTree.ParseText(block.Text, Language);
        _root = tree.GetRoot();
        var usings = block.Text.Contains("WebApplication.", StringComparison.Ordinal) ? ConsoleUsings.Concat(WebUsings) : ConsoleUsings;
        var implicitUsings = string.Concat(usings.Select(space => $"global using {space};\n"));
        _compilation = CSharpCompilation.Create(
            name,
            [tree, CSharpSyntaxTree.ParseText(implicitUsings, Language)],
            References.Value,
            new(Kind(), nullableContextOptions: NullableContextOptions.Enable));
    }

    /// <summary>The comment lines directly after each Console.WriteLine.</summary>
    public string ExpectedOutput
    {
        get
        {
            var lines = _block.Text.Split('\n');
            var ends = _root.DescendantNodes().OfType<InvocationExpressionSyntax>()
                .Where(call => call.Expression.ToString() == "Console.WriteLine")
                .Select(call => (SyntaxNode?)call.FirstAncestorOrSelf<StatementSyntax>() ?? call)
                .Select(statement => statement.GetLocation().GetLineSpan().EndLinePosition.Line)
                .Distinct()
                .Order();
            return string.Join('\n', ends.SelectMany(end => lines
                .Skip(end + 1)
                .Select(line => line.Trim())
                .TakeWhile(line => line == "//" || line.StartsWith("// ", StringComparison.Ordinal))
                .Select(line => line.Length > 3 ? line[3..] : "")));
        }
    }

    /// <summary>Writes the program; returns the errors of the compiler with their lines in the page.</summary>
    public IReadOnlyList<string> Compile(Stream program)
    {
        var result = _compilation.Emit(program);
        return
        [
            .. result.Diagnostics
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                .Select(diagnostic => $"{_block.Page}:{_block.Line + LineOf(diagnostic)}: the csharp block at line {_block.Line} "
                    + $"does not compile: {diagnostic.Id} {diagnostic.GetMessage(CultureInfo.InvariantCulture)}"),
        ];
    }

    private static int LineOf(Diagnostic diagnostic) =>
        diagnostic.Location.IsInSource ? diagnostic.Location.GetLineSpan().StartLinePosition.Line : 0;

    // A block that is only compiled can have types without a program.
    private OutputKind Kind() =>
        _block.NoRunReason is null || _root.ChildNodes().OfType<GlobalStatementSyntax>().Any()
            ? OutputKind.ConsoleApplication
            : OutputKind.DynamicallyLinkedLibrary;
}
