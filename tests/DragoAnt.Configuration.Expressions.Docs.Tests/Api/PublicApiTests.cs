using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class PublicApiTests
{
    // Users and agents read these ids: CONTRIBUTING.md says how to change the list.
    private static readonly string[] Codes =
    [
        "argument-count", "bad-name", "bad-timeout", "command-not-found", "computed-key", "config-chain", "content-root", "cycle",
        "empty-variable-name", "environment-not-certain", "expressions-missing", "extension-not-added", "fallback-arguments", "fallback-owner", "fallback-unknown",
        "format-failed", "function-failed", "function-stopped", "key-not-set", "later-override", "later-source", "must-be-last",
        "name-conflict", "no-login", "no-value", "not-local", "not-the-root", "permissions-unknown", "preset-key", "preset-list",
        "preset-section", "preset-text", "presets-off", "reads-itself", "rename", "reserved-name", "schema-in-schema", "section-name", "several-logins",
        "several-presets", "source-inserted", "store-unavailable", "syntax", "ticket-settings", "timeout", "unknown-format",
        "unknown-function", "unknown-preset", "unknown-setting", "unused-variable",
    ];

    [Fact]
    public void The_codes_of_the_errors_change_only_on_purpose() => ErrorTexts.Anchors.Should().Equal(Codes);

    [Fact]
    public void The_public_api_changes_only_on_purpose()
    {
        string[] list = Repository.Read(PublicApiList.File).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        var changes = PublicApiList.FindChanges(list, [.. LoadPackages().SelectMany(PublicApiList.Describe)]);

        string.Join('\n', changes).Should().BeEmpty();
    }

    [Fact]
    public void An_added_a_removed_and_a_changed_member_are_changes()
    {
        const string code = """
            namespace Shop;

            public class Contoso
            {
                public string? Name { get; init; }
                protected internal void Run(int count = 1) { }
                internal void Hidden() { }
            }

            public sealed class Retail : Contoso;

            public abstract class Shelf<T> where T : Contoso;

            public enum Size { Small }
            """;
        var compilation = CSharpCompilation.Create(
            "sample",
            [CSharpSyntaxTree.ParseText(code)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        List<string> lines = [.. PublicApiList.Describe(compilation.Assembly)];

        lines.Should().BeEquivalentTo(
            "class Contoso in Shop",
            "public Contoso.Contoso()",
            "public string? Contoso.Name { get; init; }",
            "protected internal void Contoso.Run(int count = 1)",
            "sealed class Retail : Contoso in Shop",
            "public Retail.Retail()",
            "abstract class Shelf<T> where T : Contoso in Shop",
            "protected Shelf<T>.Shelf()",
            "enum Size in Shop",
            "Size.Small = 0");
        PublicApiList.FindChanges(lines, lines).Should().BeEmpty();
        PublicApiList.FindChanges(["class Contoso", "class Old"], ["class Contoso", "class New"]).Should().Equal("+ class New", "- class Old");
    }

    [Fact]
    public void Every_public_member_has_a_sentence_an_example_and_a_link_to_a_section()
    {
        var links = new SiteLinks(Repository.SitePages);

        var problems = LoadPackages().SelectMany(package => DocCommentCheck.FindProblems(package, links));

        // One text shows all of them; an empty list would show only the first one.
        string.Join('\n', problems).Should().BeEmpty();
    }

    private static List<IAssemblySymbol> LoadPackages()
    {
        var packages = Assemblies.Packages.Select(assembly => MetadataReference.CreateFromFile(
            assembly.Location,
            documentation: new XmlFile(Path.ChangeExtension(assembly.Location, ".xml")))).ToList();
        var others = Assemblies.All.Except(packages.Select(package => package.FilePath!), StringComparer.OrdinalIgnoreCase)
            .Select(file => MetadataReference.CreateFromFile(file));
        var compilation = CSharpCompilation.Create("api", references: [.. packages, .. others]);

        return [.. packages.Select(package => (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(package)!)];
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
