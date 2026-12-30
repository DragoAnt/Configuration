using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class PublicApiTests
{
    [Fact]
    public void Every_public_member_has_a_sentence_an_example_and_a_link_to_a_section()
    {
        var links = new SiteLinks(Repository.SitePages);
        var packages = Assemblies.Packages.Select(assembly => MetadataReference.CreateFromFile(
            assembly.Location,
            documentation: new XmlFile(Path.ChangeExtension(assembly.Location, ".xml")))).ToList();
        var others = Assemblies.All.Except(packages.Select(package => package.FilePath!), StringComparer.OrdinalIgnoreCase)
            .Select(file => MetadataReference.CreateFromFile(file));
        var compilation = CSharpCompilation.Create("api", references: [.. packages, .. others]);

        var problems = packages.Select(package => (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(package)!)
            .SelectMany(package => DocCommentCheck.FindProblems(package, links));

        // One text shows all of them; an empty list would show only the first one.
        string.Join('\n', problems).Should().BeEmpty();
    }

    [Fact]
    public void A_missing_part_of_a_comment_is_a_problem()
    {
        const string code = """
            /// <summary>A.</summary>
            /// <remarks><see href="https://dragoant.github.io/Configuration/a/#one"/></remarks>
            /// <example><code>x</code></example>
            public class Contoso
            {
                public const string Bare = "";

                /// <summary>A.</summary>
                /// <remarks><see href="https://dragoant.github.io/Configuration/a/"/></remarks>
                /// <example><code>x</code></example>
                public const string OnlyPage = "";

                /// <summary>A.</summary>
                /// <remarks><see href="https://dragoant.github.io/Configuration/a/#two"/></remarks>
                /// <example><code>x</code></example>
                public const string NoSuchSection = "";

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

        var links = new SiteLinks(new Dictionary<string, MarkdownPage> { ["a.md"] = MarkdownPage.Parse("a.md", "# A\n## One\n") });

        DocCommentCheck.FindProblems(compilation.Assembly, links).Should().BeEquivalentTo(
            "Contoso.Bare has no summary, no example, no link to an existing section.",
            "Contoso.OnlyPage has no link to an existing section.",
            "Contoso.NoSuchSection has no link to an existing section.",
            "Contoso.Partly() has no example, no link to an existing section.",
            "Mode has no summary, no example, no link to an existing section.",
            "Mode.First has no summary, no example, no link to an existing section.");
    }

    [Fact]
    public void Every_error_has_a_fix_and_a_link()
    {
        ErrorTexts.ByMethod.Should().NotBeEmpty().And.OnlyContain(error => ErrorTexts.HasFixAndLink(error.Value));
        ErrorTexts.Anchors.Should().Contain(["syntax", "no-value", "later-source"]);
    }

    [Fact]
    public void Every_error_has_a_code_that_is_the_anchor_of_its_link() => ErrorTexts.WithWrongCode.Should().BeEmpty();

    [Fact]
    public void Every_error_is_one_line() => ErrorTexts.ByMethod.Values.Should().NotContain(text => text.Contains('\n'));
}
