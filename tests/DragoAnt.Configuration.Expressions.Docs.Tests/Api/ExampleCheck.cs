using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Compiles short pieces of code that use the usual names, such as <c>o</c>, <c>git</c> or <c>ctx</c>.</summary>
internal static class ExampleCheck
{
    private const string Shared = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Security;
        global using Azure.Identity;
        global using DragoAnt.Configuration.Expressions;
        global using Microsoft.Extensions.Configuration;
        global using Microsoft.Extensions.Hosting;
        global using Microsoft.Extensions.Logging;

        public class ContosoContext(ExpressionContext context) : ExpressionContext(context);

        public abstract class ContosoExtension : ExpressionExtension<ContosoContext>;

        public static class ContosoExpressions
        {
            public static ExpressionOptions AddContoso(this ExpressionOptions options) => options.AddFunc("ticket-id", ctx => "abc-50");
        }

        public abstract class Scope
        {
            protected static ExpressionOptions o = null!;
            protected static AwsExtension aws = null!;
            protected static AzureExtension azure = null!;
            protected static DockerExtension docker = null!;
            protected static EnvironmentExtension env = null!;
            protected static GitExtension git = null!;
            protected static KeyringExtension keyring = null!;
            protected static KubernetesExtension kube = null!;
            protected static OnePasswordExtension op = null!;
            protected static VaultExtension vault = null!;
            protected static ContosoExtension contoso = null!;
            protected static ExpressionContext ctx = null!;
            protected static ExpressionException error = null!;
            protected static ExpressionMistake mistake = null!;
            protected static IConfiguration configuration = null!;
            protected static IConfigurationRoot root = null!;
            protected static IHost host = null!;
            protected static string[] args = [];
            protected static bool isLocal = true;
        }
        """;

    public static IReadOnlyList<string> FindProblems(IEnumerable<(string Name, string Code)> examples)
    {
        var trees = examples.Select((example, index) =>
            CSharpSyntaxTree.ParseText($"namespace Example{index};\n{Wrap(example.Code)}", Snippet.Language, example.Name));
        var compilation = CSharpCompilation.Create(
            "examples",
            [CSharpSyntaxTree.ParseText(Shared, Snippet.Language, "shared"), .. trees],
            Snippet.References.Value,
            new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        return
        [
            .. compilation.GetDiagnostics()
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error || IsAboutNull(diagnostic))
                .Select(diagnostic => $"{diagnostic.Location.SourceTree?.FilePath}: {diagnostic.Id} {diagnostic.GetMessage(CultureInfo.InvariantCulture)}"),
        ];
    }

    private static bool IsAboutNull(Diagnostic diagnostic) =>
        diagnostic.Severity == DiagnosticSeverity.Warning && diagnostic.Id.StartsWith("CS86", StringComparison.Ordinal);

    private static string Wrap(string code)
    {
        if (code.StartsWith("public ", StringComparison.Ordinal))
            return code;
        if (code.StartsWith("protected override ", StringComparison.Ordinal))
            return $"public abstract class Example : ExpressionExtension<ContosoContext> {{ {code} }}";

        var isOfHost = code.Contains("AddConfigurationExpressions") || code.Contains("builder.Configuration.");
        var builder = isOfHost ? "IHostApplicationBuilder" : "IConfigurationBuilder";

        // The code can end with a comment.
        return $"public abstract class Example : Scope {{ static {builder} builder = null!; static void Run() {{ {code}\n; }} }}";
    }
}
