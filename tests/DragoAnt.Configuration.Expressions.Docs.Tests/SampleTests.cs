using System.Xml.Linq;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>A sample is copied without the files around it.</summary>
public sealed class SampleTests
{
    private const string Engine = "DragoAnt.Configuration.Expressions";

    public static TheoryData<string> Projects => [.. Repository.FindFiles("samples", "*.csproj")];

    [Theory]
    [MemberData(nameof(Projects))]
    public void The_project_of_a_sample_has_its_own_settings(string path)
    {
        var project = XDocument.Parse(Repository.Read(path));

        project.Descendants("Nullable").Select(each => each.Value).Should().Equal("enable");
        project.Descendants("ImplicitUsings").Select(each => each.Value).Should().Equal("enable");
    }

    [Theory]
    [MemberData(nameof(Projects))]
    public void The_project_of_a_sample_has_the_version_of_its_package(string path)
    {
        var project = XDocument.Parse(Repository.Read(path));
        var versions = project.Descendants("PackageReference")
            .Where(each => each.Attribute("Include")?.Value == Engine)
            .Select(each => each.Attribute("Version")?.Value)
            .ToList();
        if (versions.Count == 0)
            return;

        versions.Should().Equal("$(ExpressionsVersion)");
        project.Descendants("ExpressionsVersion").Should().ContainSingle()
            .Which.Attribute("Condition")?.Value.Should().Be("'$(ExpressionsVersion)' == ''");
    }

    [Fact]
    public void The_samples_use_the_version_of_the_repository()
    {
        var version = XDocument.Parse(Repository.Read("Directory.Version.props")).Descendants("VersionPrefix").Single().Value;
        var defaults = Repository.FindFiles("samples", "*.csproj")
            .SelectMany(path => XDocument.Parse(Repository.Read(path)).Descendants("ExpressionsVersion"))
            .Select(each => each.Value);

        defaults.Should().NotBeEmpty().And.AllBe(version);
    }
}
