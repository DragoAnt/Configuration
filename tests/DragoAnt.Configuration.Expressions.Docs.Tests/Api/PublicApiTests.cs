using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class PublicApiTests
{
    [Fact]
    public void Every_public_member_has_a_sentence_an_example_and_a_link()
    {
        var packages = Assemblies.Packages.Select(assembly => MetadataReference.CreateFromFile(
            assembly.Location,
            documentation: new XmlFile(Path.ChangeExtension(assembly.Location, ".xml")))).ToList();
        var others = Assemblies.All.Except(packages.Select(package => package.FilePath!), StringComparer.OrdinalIgnoreCase)
            .Select(file => MetadataReference.CreateFromFile(file));
        var compilation = CSharpCompilation.Create("api", references: [.. packages, .. others]);

        packages.Select(package => (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(package)!)
            .SelectMany(DocCommentCheck.FindProblems)
            .Should().BeEmpty();
    }

    [Fact]
    public void A_missing_part_of_a_comment_is_a_problem()
    {
        const string code = """
            /// <summary>A.</summary>
            /// <remarks><see href="https://dragoant.github.io/Configuration/"/></remarks>
            /// <example><code>x</code></example>
            public class Contoso
            {
                public const string Bare = "";

                /// <summary>A.</summary>
                /// <remarks><see href="https://contoso.com/"/></remarks>
                /// <example><code> </code></example>
                protected void Partly() { }

                public override string ToString() => "";

                internal void Hidden() { }

                private protected void AlsoHidden() { }
            }

            public enum Mode { First }
            """;
        var tree = CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(documentationMode: DocumentationMode.Parse));
        var compilation = CSharpCompilation.Create("sample", [tree]);

        DocCommentCheck.FindProblems(compilation.Assembly).Should().BeEquivalentTo(
            "Contoso.Bare has no summary, no example, no link.",
            "Contoso.Partly() has no example, no link.",
            "Mode has no summary, no example, no link.",
            "Mode.First has no summary, no example, no link.");
    }

    [Fact]
    public void Every_error_has_a_fix_and_a_link()
    {
        ErrorTexts.ByMethod.Should().NotBeEmpty().And.OnlyContain(error => ErrorTexts.HasFixAndLink(error.Value));
        ErrorTexts.Anchors.Should().Contain(["syntax", "no-value", "later-source"]);
    }
}
