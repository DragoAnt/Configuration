namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class PackageTests(PackedPackages packages) : IClassFixture<PackedPackages>
{
    private const string Engine = "DragoAnt.Configuration.Expressions";
    private const string Aws = $"{Engine}.Aws";
    private const string Azure = $"{Engine}.Azure";

    [Fact]
    public void There_are_three_packages() => packages.Ids.Should().Equal(Engine, Aws, Azure);

    [Fact]
    public void The_engine_has_its_comments_the_skill_and_the_notices() => packages.Open(Engine).Files.Should().BeEquivalentTo(
        [
            .. CommonFiles(Engine),
            "THIRD-PARTY-NOTICES.md",
            .. new[] { "SKILL.md", "examples.md", "stores.md", "errors.md", "testing.md" }
                .Select(file => $"{Repository.SkillFolder}/{file}"),
        ]);

    [Theory]
    [InlineData(Aws)]
    [InlineData(Azure)]
    public void An_extension_has_its_comments(string id) =>
        packages.Open(id).Files.Should().BeEquivalentTo(CommonFiles(id));

    [Theory]
    [InlineData(Engine, "Microsoft.Extensions.Configuration", "Microsoft.Extensions.Hosting.Abstractions")]
    [InlineData(
        Aws,
        "AWSSDK.SSO",
        "AWSSDK.SSOOIDC",
        "AWSSDK.SecretsManager",
        "AWSSDK.SecurityToken",
        "AWSSDK.SimpleSystemsManagement",
        Engine)]
    public void A_package_needs_only_the_packages_of_the_design(string id, params string[] expected)
    {
        var dependencies = packages.Open(id).Dependencies;

        dependencies.Keys.Should().BeEquivalentTo("net8.0", "net10.0");
        dependencies.Values.Should().AllSatisfy(group => group.Should().BeEquivalentTo(expected));
    }

    [Fact]
    public void Azure_needs_a_safe_json_package_only_for_net8()
    {
        string[] both = ["Azure.Identity", "Azure.Security.KeyVault.Secrets", Engine];

        var dependencies = packages.Open(Azure).Dependencies;

        dependencies.Keys.Should().BeEquivalentTo("net8.0", "net10.0");
        dependencies["net8.0"].Should().BeEquivalentTo([.. both, "System.Text.Json"]);
        dependencies["net10.0"].Should().BeEquivalentTo(both);
    }

    // The build SDK gives package.readme.md the name readme.md in the package.
    private static IEnumerable<string> CommonFiles(string id) =>
    [
        "readme.md",
        "icon.png",
        .. new[] { "net8.0", "net10.0" }.SelectMany(framework => new[] { $"lib/{framework}/{id}.dll", $"lib/{framework}/{id}.xml" }),
    ];
}
