using System.Reflection;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>The files of this repository that a reader gets.</summary>
internal static class Repository
{
    public const string SkillFolder = "skills/dragoant-configuration-expressions";

    private const string DocsFolder = "docs";
    private const string PackageReadme = "package.readme.md";

    private static readonly Lazy<IReadOnlyList<MarkdownPage>> AllPages = new(FindPages);

    public static string Root { get; } = Metadata("RepositoryRoot");

    public static string BuildConfiguration { get; } = Metadata("BuildConfiguration");

    /// <summary>The README, the package readmes, the documentation and the skill.</summary>
    public static IReadOnlyList<MarkdownPage> Pages => AllPages.Value;

    /// <summary>The pages of the site by their path below docs.</summary>
    public static IReadOnlyDictionary<string, MarkdownPage> SitePages => Pages
        .Where(page => page.Path.StartsWith($"{DocsFolder}/", StringComparison.Ordinal))
        .ToDictionary(page => page.Path[(DocsFolder.Length + 1)..], StringComparer.Ordinal);

    public static IEnumerable<(string Path, string Text)> Sources =>
        FindFiles("src", "*.cs").Select(path => (path, Read(path)));

    /// <summary>A package readme and the skill are read without the repository around them.</summary>
    public static bool IsReadAlone(MarkdownPage page) =>
        Path.GetFileName(page.Path) == PackageReadme || page.Path.StartsWith("skills/", StringComparison.Ordinal);

    public static string Read(string path) =>
        File.ReadAllText(Path.Combine(Root, path)).ReplaceLineEndings("\n");

    public static IEnumerable<string> FindFiles(string folder, string pattern)
    {
        var start = Path.Combine(Root, folder);
        return !Directory.Exists(start) ? [] : Directory.EnumerateFiles(start, pattern, SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(Root, file).Replace('\\', '/'))
            .Where(path => !path.Split('/').Any(part => part is "bin" or "obj"))
            .Order(StringComparer.Ordinal);
    }

    private static List<MarkdownPage> FindPages() =>
    [
        .. new[] { "README.md" }
            .Concat(FindFiles("src", PackageReadme))
            .Concat(FindFiles(DocsFolder, "*.md"))
            .Concat(FindFiles("skills", "*.md"))
            .Select(path => MarkdownPage.Parse(path, Read(path))),
    ];

    private static string Metadata(string key) => typeof(Repository).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == key).Value!;
}
