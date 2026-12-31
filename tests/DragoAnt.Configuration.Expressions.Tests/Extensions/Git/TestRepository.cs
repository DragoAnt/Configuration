using System.Globalization;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Repositories of the real git in one temp folder, and values that are read with them.</summary>
internal sealed class TestRepository(bool hasShortPath = false) : IDisposable
{
    public const string ReftableHead = "ref: refs/heads/.invalid\n";

    private static readonly string[] Settings =
    [
        "-c", "user.name=Robin Poe",
        "-c", "user.email=robin.poe@contoso.example",
        "-c", "commit.gpgsign=false",
        "-c", "core.hooksPath=contoso-no-hooks",
        "-c", "protocol.file.allow=always",
        "-c", "maintenance.auto=false",
    ];

    private readonly TempFolder _temp = CreateTemp(hasShortPath);
    private readonly List<LocalValues<GitExtension>> _values = [];

    public string Main => Folder("main");

    public string Folder(params string[] names) => Path.Combine([_temp.Path, .. names]);

    public string AddFolder(params string[] names) => Directory.CreateDirectory(Folder(names)).FullName;

    public string Init(string name = "main", params string[] options)
    {
        Git(_temp.Path, ["init", "--template=", "-b", "main", .. options, name]);
        return Folder(name);
    }

    public string InitWithCommit(string name = "main", params string[] options)
    {
        var folder = Init(name, options);
        Git(folder, "commit", "--allow-empty", "-m", "First");
        return folder;
    }

    public string AddWorktree(string name, string branch)
    {
        Git(Main, "worktree", "add", "-b", branch, Folder(name));
        return Folder(name);
    }

    public string AddSubmodule(string parent, string name)
    {
        var source = InitWithCommit($"{name}-source");
        Git(parent, "submodule", "add", source, name);
        return Path.Combine(parent, name);
    }

    public static void Git(string folder, params string[] arguments)
    {
        if (TryGit(folder, arguments) is null)
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed.");
    }

    public static void WriteHead(string folder, string text) => File.WriteAllText(Path.Combine(folder, ".git", "HEAD"), text);

    public LocalValues<GitExtension> Open(string? folder, Action<GitExtension>? configure = null)
    {
        var values = new LocalValues<GitExtension>(folder, configure);
        _values.Add(values);
        return values;
    }

    /// <summary>Reads the branch, null for no value, and checks that git gives the same answer.</summary>
    public string? ReadBranch(string folder)
    {
        const string none = "no value";
        var branch = Open(folder).Read($"~{{branch ?? {none}}}");

        branch.Should().Be(TryGit(folder, "symbolic-ref", "--short", "HEAD") ?? none);
        return branch == none ? null : branch;
    }

    public void SkipWithoutReftable()
    {
        var parts = TryGit(_temp.Path, "version")!.Split(' ')[2].Split('.');
        var version = new Version(
            int.Parse(parts[0], CultureInfo.InvariantCulture),
            int.Parse(parts[1], CultureInfo.InvariantCulture));
        Assert.SkipWhen(version < new Version(2, 45), "This git is older than 2.45, which brought reftable.");
    }

    /// <summary>For a test whose folder must have no repository above it.</summary>
    public void SkipInsideRepository() =>
        Assert.SkipWhen(IsInRepository(_temp.Path), "The temp folder is inside a repository, so every folder in it belongs to one.");

    public void Dispose()
    {
        _values.ForEach(values => values.Dispose());

        // Git writes its objects read-only, and Windows does not delete such files.
        foreach (var file in new DirectoryInfo(_temp.Path).EnumerateFiles("*", SearchOption.AllDirectories))
            file.IsReadOnly = false;
        _temp.Dispose();
    }

    // Inside a repository, a detached HEAD ends the search here, with the same answer as without a repository.
    private static TempFolder CreateTemp(bool hasShortPath)
    {
        var temp = new TempFolder(hasShortPath);
        if (IsInRepository(temp.Path))
        {
            Directory.CreateDirectory(Path.Combine(temp.Path, ".git"));
            WriteHead(temp.Path, new string('a', 40));
        }

        return temp;
    }

    private static bool IsInRepository(string folder)
    {
        for (var parent = Path.GetDirectoryName(folder); parent is not null; parent = Path.GetDirectoryName(parent))
        {
            var git = Path.Combine(parent, ".git");
            if (Directory.Exists(git) || File.Exists(git))
                return true;
        }

        return false;
    }

    private static string? TryGit(string folder, params string[] arguments) =>
        new ExpressionContext(folder, TestContext.Current.CancellationToken).RunCommand("git", [.. Settings, .. arguments]);
}
