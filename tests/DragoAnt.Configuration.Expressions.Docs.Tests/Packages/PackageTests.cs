using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class PackageTests(PackedPackages packages) : IClassFixture<PackedPackages>
{
    private const string Notices = "THIRD-PARTY-NOTICES.md";

    private const string Engine = "DragoAnt.Configuration.Expressions";
    private const string Aws = $"{Engine}.Aws";
    private const string Azure = $"{Engine}.Azure";

    private const string Net10 = "net10.0";
    private const string Net11 = "net11.0";

    // NuGet writes the same framework in two ways: for a folder and for a group of dependencies.
    private const string StandardFolder = "netstandard2.0";
    private const string StandardGroup = ".NETStandard2.0";

    [Fact]
    public void There_are_three_packages() => packages.Ids.Should().Equal(Engine, Aws, Azure);

    [Fact]
    public void The_engine_has_its_comments_the_skill_and_the_notices() => packages.Open(Engine).Files.Should().BeEquivalentTo(
        [
            .. CommonFiles(Engine),
            .. new[] { "SKILL.md", "examples.md", "stores.md", "errors.md", "testing.md", "check-secrets.cs", "Directory.Build.props" }
                .Select(file => $"{Repository.SkillFolder}/{file}"),
        ]);

    [Theory]
    [InlineData(Aws)]
    [InlineData(Azure)]
    public void An_extension_has_its_comments_and_the_notices(string id) =>
        packages.Open(id).Files.Should().BeEquivalentTo(CommonFiles(id));

    [Theory]
    [InlineData(Engine)]
    [InlineData(Aws)]
    [InlineData(Azure)]
    public void The_comments_for_dotnet_standard_are_only_ours_and_the_same_as_for_dotnet(string id)
    {
        var standard = Comments(id, StandardFolder);
        var other = Comments(id, Net10);

        standard.Keys.Should().NotBeEmpty().And.OnlyContain(name => IsOurName(name));
        standard.Keys.Should().Contain(other.Keys.Where(name => name.StartsWith("T:DragoAnt.", StringComparison.Ordinal)
            || name.StartsWith("T:Microsoft.Extensions.", StringComparison.Ordinal)));
        foreach (var name in standard.Keys.Intersect(other.Keys, StringComparer.Ordinal))
            standard[name].Should().Be(other[name], name);
    }

    [Fact]
    public void The_notices_name_the_source_code_that_is_compiled_into_the_packages() =>
        Encoding.UTF8.GetString(packages.ReadFile(Engine, Notices)).Should().Contain("## dotnet/sourcelink").And.Contain("## Polyfill");

    [Theory]
    [InlineData(
        Aws,
        "AWSSDK.Signin",
        "AWSSDK.SSO",
        "AWSSDK.SSOOIDC",
        "AWSSDK.SecretsManager",
        "AWSSDK.SecurityToken",
        "AWSSDK.SimpleSystemsManagement",
        Engine)]
    [InlineData(Azure, "Azure.Identity", "Azure.Security.KeyVault.Secrets", Engine)]
    public void An_extension_needs_only_the_packages_of_the_design(string id, params string[] expected)
    {
        var dependencies = packages.Open(id).Dependencies;

        dependencies.Keys.Should().BeEquivalentTo(StandardGroup, Net10, Net11);
        dependencies.Values.Should().AllSatisfy(group => group.Should().BeEquivalentTo(expected));
    }

    [Fact]
    public void Every_search_finds_a_package_that_has_all_its_words()
    {
        var packageWords = packages.Ids.Select(packages.ReadSearchWords).ToList();
        var searches = Repository.Read(".github/nuget-searches.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries);

        searches.Should().NotBeEmpty();
        searches.Where(search => !packageWords.Any(words => search.Split(' ').All(words.Contains))).Should().BeEmpty();
    }

    [Fact]
    public void The_engine_needs_only_what_its_target_does_not_have()
    {
        const string configuration = "Microsoft.Extensions.Configuration";
        const string hosting = "Microsoft.Extensions.Hosting.Abstractions";

        var dependencies = packages.Open(Engine).Dependencies;

        dependencies.Keys.Should().BeEquivalentTo(StandardGroup, Net10, Net11);
        dependencies[StandardGroup].Should().BeEquivalentTo(
            configuration, hosting, "Microsoft.Bcl.TimeProvider", "System.Text.Json");
        dependencies[Net10].Should().BeEquivalentTo(configuration, hosting);
        dependencies[Net11].Should().BeEquivalentTo(configuration);
    }

    [Theory]
    [InlineData(Engine)]
    [InlineData(Aws)]
    [InlineData(Azure)]
    public void The_public_api_is_the_same_in_every_target(string id)
    {
        var expected = PublicApi(id, Net10);

        expected.Should().Contain(line => line.StartsWith("T:DragoAnt.", StringComparison.Ordinal));
        PublicApi(id, Net11).Should().Equal(expected);
        PublicApi(id, StandardFolder).Should().Equal(expected);
    }

    private List<string> PublicApi(string id, string framework)
    {
        var reference = MetadataReference.CreateFromImage(packages.ReadFile(id, $"lib/{framework}/{id}.dll"));
        var compilation = CSharpCompilation.Create("api", references: [reference]);
        return [.. DocCommentCheck.DescribeApi((IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(reference)!)];
    }

    private static bool IsOurName(string name) =>
        name[2..].StartsWith("DragoAnt.", StringComparison.Ordinal)
        || name[2..].StartsWith("Microsoft.Extensions.", StringComparison.Ordinal);

    private Dictionary<string, string> Comments(string id, string framework)
    {
        using var stream = new MemoryStream(packages.ReadFile(id, $"lib/{framework}/{id}.xml"));
        return XDocument.Load(stream, LoadOptions.PreserveWhitespace).Descendants("member").ToDictionary(
            member => member.Attribute("name")!.Value,
            member => member.ToString(SaveOptions.DisableFormatting),
            StringComparer.Ordinal);
    }

    // The build SDK gives package.readme.md the name readme.md in the package.
    private static IEnumerable<string> CommonFiles(string id) =>
    [
        "readme.md",
        "icon.png",
        Notices,
        .. new[] { StandardFolder, Net10, Net11 }
            .SelectMany(framework => new[] { $"lib/{framework}/{id}.dll", $"lib/{framework}/{id}.xml" }),
    ];
}
