namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A project in a folder whose name has letters that a shell, a URI or another code page reads in another way.</summary>
public sealed class OddFolderTests : IDisposable
{
    private readonly TestRepository _git = new();

    public static TheoryData<string> Names =>
    [
        "做好事",
        "it's a repo",
        "größe = 1, 2",
        "a&b;c %TEMP% 100%",
        "#1 [x] (y) {z} @",
        "$HOME `x` !a! ^b ~{branch}",
    ];

    public void Dispose() => _git.Dispose();

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_function_works_in_a_folder_with_an_odd_name(string name)
    {
        var folder = _git.InitWithCommit(name);
        TestRepository.Git(folder, "commit", "--allow-empty", "-m", "ABC-50 做好事");
        var worktree = Path.Combine(_git.Folder("trees"), name);
        TestRepository.Git(folder, "worktree", "add", "-b", $"feature/{name.Length}", worktree);
        File.WriteAllText(Path.Combine(worktree, "db.txt"), "pwd-做\n");

        _git.ReadBranch(folder).Should().Be("main");
        _git.ReadBranch(worktree).Should().Be($"feature/{name.Length}");
        _git.Open(worktree, git => (git.TicketProjects, git.TicketFromCommit) = (["ABC"], true)).Read("~{ticket}").Should().Be("ABC-50");
        using var values = new LocalValues<EnvironmentExtension>(worktree);
        values.Read("~{file(db.txt)}").Should().Be("pwd-做");
        new ExpressionContext(worktree, TestContext.Current.CancellationToken).RunCommand(Probe.File, "repeat", name, "1").Should().Be(name);
    }

    [Fact]
    public void A_reftable_repository_works_in_a_folder_with_an_odd_name()
    {
        _git.SkipWithoutReftable();

        _git.ReadBranch(_git.Init("做好事; it's 100%", "--ref-format=reftable")).Should().Be("main");
    }

    [Fact]
    public void A_repository_with_long_commit_ids_works()
    {
        var folder = _git.InitWithCommit(options: "--object-format=sha256");

        _git.ReadBranch(folder).Should().Be("main");
        TestRepository.Git(folder, "checkout", "--detach");
        _git.ReadBranch(folder).Should().BeNull();
    }

    [Fact]
    public void A_separator_at_the_end_of_the_content_root_changes_nothing()
    {
        var folder = _git.Init();
        File.WriteAllText(Path.Combine(folder, "db.txt"), "pwd");
        using var values = new LocalValues<EnvironmentExtension>(folder + Path.DirectorySeparatorChar);

        _git.ReadBranch(folder + Path.DirectorySeparatorChar).Should().Be("main");
        values.Read("~{file(db.txt)}").Should().Be("pwd");
    }

    [Fact]
    public void The_long_form_of_a_windows_path_is_a_content_root_too()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), @"Only Windows has \\?\.");
#if NETFRAMEWORK
        Assert.Skip(".NET Framework refuses such a path.");
#endif
        var root = $@"\\?\{_git.Init()}";
        File.WriteAllText(Path.Combine(root, "db.txt"), "pwd");
        using var values = new LocalValues<EnvironmentExtension>(root);

        _git.Open(root).Read("~{branch}").Should().Be("main");
        values.Read("~{file(db.txt)}").Should().Be("pwd");
        values.Fail($"~{{file('{root}/db.txt') ?? none}}").Should().Contain("its path is wrong", @"Windows reads no '/' behind \\?\");
    }

    [Fact]
    public void A_command_in_a_path_of_more_than_260_characters_works_or_says_why()
    {
        var folder = _git.Init();
        while (folder.Length < 280)
            folder = Path.Combine(folder, new string('x', 50));
#if NETFRAMEWORK
        Assert.Skip(".NET Framework creates such a folder only with a setting of the application.");
#else
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "db.txt"), "pwd");
        using var values = new LocalValues<EnvironmentExtension>(folder);
        var run = () => new ExpressionContext(folder, TestContext.Current.CancellationToken).RunCommand(Probe.File, "folder");

        _git.Open(folder).Read("~{branch}").Should().Be("main");
        values.Read("~{file(db.txt)}").Should().Be("pwd");
        if (OperatingSystem.IsWindows())
            run.Should().Throw<ExpressionException>().Which.Message.Should().Contain("the content root").And.Contain("too long").And.NotContain("arguments");
        else
            run().Should().EndWith(Path.GetFileName(folder));
#endif
    }
}
