using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;

namespace DragoAnt.Configuration.Expressions.Package.Tests;

/// <summary>What NuGet gives to an application that has only one of the packages, read from the restore of this project.</summary>
internal static class RestoredPackages
{
    private static readonly Lazy<Dictionary<string, Library>> Libraries = new(Read);

    /// <summary>The assemblies that the package refers to, and that neither its dependencies nor the framework have.</summary>
    public static IReadOnlyList<string> FindMissingReferences(string package)
    {
        var assemblies = FindAssemblies(package);
        return
        [
            .. Assembly.Load(package).GetReferencedAssemblies()
                .Select(reference => reference.Name!)
                .Where(name => !assemblies.Contains(name) && !IsInFramework(name)),
        ];
    }

    /// <summary>The assemblies of the package and of everything it depends on.</summary>
    public static HashSet<string> FindAssemblies(string package)
    {
        HashSet<string> found = new(StringComparer.OrdinalIgnoreCase);
        Queue<string> open = new([package]);
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        while (open.Count > 0)
        {
            // NuGet leaves out a package that the framework already has.
            var name = open.Dequeue();
            if (!seen.Add(name) || !Libraries.Value.TryGetValue(name, out var library))
                continue;

            found.UnionWith(library.Assemblies);
            foreach (var dependency in library.Dependencies)
                open.Enqueue(dependency);
        }

        return found;
    }

    private static bool IsInFramework(string assembly) =>
        File.Exists(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), $"{assembly}.dll"));

    private static Dictionary<string, Library> Read()
    {
        using var assets = JsonDocument.Parse(File.ReadAllText(Metadata("ProjectAssetsFile")));
        string[] names =
        [
            Metadata("TargetFramework"),
            typeof(RestoredPackages).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()!.FrameworkName,
        ];
        var target = assets.RootElement.GetProperty("targets").EnumerateObject().First(each => names.Contains(each.Name)).Value;
        return target.EnumerateObject().ToDictionary(
            library => library.Name.Split('/')[0],
            library => new Library(
                [.. Keys(library.Value, "dependencies")],
                [.. Keys(library.Value, "runtime").Select(path => Path.GetFileNameWithoutExtension(path))]),
            StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> Keys(JsonElement library, string part) =>
        library.TryGetProperty(part, out var values) ? values.EnumerateObject().Select(each => each.Name) : [];

    private static string Metadata(string key) => typeof(RestoredPackages).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == key).Value!;

    private sealed class Library(IReadOnlyList<string> dependencies, IReadOnlyList<string> assemblies)
    {
        public IReadOnlyList<string> Dependencies => dependencies;

        public IReadOnlyList<string> Assemblies => assemblies;
    }
}
