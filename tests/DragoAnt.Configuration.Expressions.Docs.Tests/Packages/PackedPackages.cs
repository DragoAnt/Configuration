using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>What a packed file has: its files, and for each framework the packages it needs.</summary>
internal sealed record PackedPackage(IReadOnlyList<string> Files, IReadOnlyDictionary<string, IReadOnlyList<string>> Dependencies);

/// <summary>Packs the solution once, from the build that runs these tests.</summary>
public sealed class PackedPackages : IAsyncLifetime
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("docs-packages-");

    public async ValueTask InitializeAsync()
    {
        string[] arguments =
        [
            "pack", "Configuration.slnx", "--no-build", "--configuration", Repository.BuildConfiguration,
            "--output", _temp.FullName, "-nodeReuse:false", "-maxCpuCount:2",
        ];
        var start = new ProcessStartInfo(ProcessRunner.DotNet, arguments) { WorkingDirectory = Repository.Root };
        var result = await ProcessRunner.Run(start, Limit, TestContext.Current.CancellationToken);
        result.ExitCode.Should().Be(0, "dotnet pack must work:\n{0}\n{1}", result.Output, result.Error);
    }

    public ValueTask DisposeAsync()
    {
        _temp.Delete(recursive: true);
        return ValueTask.CompletedTask;
    }

    internal IReadOnlyList<string> Ids =>
        [.. _temp.EnumerateFiles("*.nupkg").Select(file => ReadSpecification(file).Id).Order(StringComparer.Ordinal)];

    internal PackedPackage Open(string id)
    {
        var file = _temp.EnumerateFiles("*.nupkg").Single(file => ReadSpecification(file).Id == id);
        using var package = ZipFile.OpenRead(file.FullName);
        var files = package.Entries.Select(entry => Uri.UnescapeDataString(entry.FullName)).Where(IsOurs).Order(StringComparer.Ordinal);
        return new([.. files], ReadSpecification(file).Dependencies);
    }

    /// <summary>The words that nuget.org searches in a package; a tag or a word with a hyphen counts only as a whole.</summary>
    internal IReadOnlySet<string> ReadSearchWords(string id)
    {
        var file = _temp.EnumerateFiles("*.nupkg").Single(file => ReadSpecification(file).Id == id);
        var elements = ReadElements(file);
        return new[] { "id", "title", "description", "tags" }
            .SelectMany(name => elements[name])
            .SelectMany(element => Regex.Matches(element.Value, @"[\p{L}\p{N}]+(-[\p{L}\p{N}]+)*"))
            .Select(word => word.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    internal byte[] ReadFile(string id, string path)
    {
        var file = _temp.EnumerateFiles("*.nupkg").Single(file => ReadSpecification(file).Id == id);
        using var package = ZipFile.OpenRead(file.FullName);
        using var stream = package.GetEntry(path)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // The other files are the envelope that NuGet writes in every package.
    private static bool IsOurs(string path) =>
        path != "[Content_Types].xml"
        && !path.StartsWith("_rels/", StringComparison.Ordinal)
        && !path.StartsWith("package/", StringComparison.Ordinal)
        && !path.EndsWith(".nuspec", StringComparison.Ordinal);

    private static ILookup<string, XElement> ReadElements(FileInfo file)
    {
        using var package = ZipFile.OpenRead(file.FullName);
        using var stream = package.Entries.Single(entry => entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal)).Open();
        return XDocument.Load(stream).Descendants().ToLookup(element => element.Name.LocalName);
    }

    private static (string Id, IReadOnlyDictionary<string, IReadOnlyList<string>> Dependencies) ReadSpecification(FileInfo file)
    {
        var elements = ReadElements(file);
        return (
            elements["id"].First().Value,
            elements["group"].ToDictionary(
                group => group.Attribute("targetFramework")!.Value,
                IReadOnlyList<string> (group) => [.. group.Elements().Select(each => each.Attribute("id")!.Value).Order(StringComparer.Ordinal)],
                StringComparer.Ordinal));
    }
}
