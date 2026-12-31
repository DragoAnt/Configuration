namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A content root behind a link: git looks above the real folder and not above the link.</summary>
public sealed class GitLinkTests : IDisposable
{
    private readonly TestRepository _git = new();
    private readonly List<string> _links = [];

    public void Dispose()
    {
        // .NET cannot delete a folder that has a junction in it, and on Linux no link whose target is gone: so the last link goes first.
        foreach (var link in Enumerable.Reverse(_links))
            Directory.Delete(link);
        _git.Dispose();
    }

    [Fact]
    public void A_link_to_a_folder_in_a_repository_belongs_to_it()
    {
        _git.Init();
        var link = AddLink(_git.Folder("work"), _git.AddFolder("main", "src", "app"));

        ReadBranch(link).Should().Be("main");
    }

    [Fact]
    public void A_folder_below_a_link_belongs_to_the_real_repository_and_not_to_the_one_around_the_link()
    {
        _git.Init();
        _git.AddFolder("main", "src", "app");
        var home = _git.Init("home", "-b", "settings");
        var link = AddLink(Path.Combine(home, "work"), _git.Folder("main", "src"));

        ReadBranch(Path.Combine(link, "app")).Should().Be("main");
    }

    [Fact]
    public void A_link_to_a_link_is_followed()
    {
        _git.InitWithCommit();
        var worktree = _git.AddWorktree("abc-50", "feature/abc-50");
        var link = AddLink(_git.Folder("second"), AddLink(_git.Folder("first"), worktree));

        ReadBranch(link).Should().Be("feature/abc-50");
        _git.Open(link).Read("~{worktree}").Should().Be("abc-50");
    }

    [Fact]
    public void A_link_out_of_a_repository_still_finds_the_one_around_it()
    {
        _git.SkipInsideRepository();
        _git.Init();
        var link = AddLink(_git.Folder("main", "app"), _git.AddFolder("outside"));

        _git.Open(link).Read("~{branch}").Should().Be("main");
    }

    private string? ReadBranch(string folder)
    {
        var context = new ExpressionContext(folder, TestContext.Current.CancellationToken);
        context.RunCommand("git", "symbolic-ref", "--short", "HEAD").Should().NotBeNull("git itself finds the repository");
        return _git.ReadBranch(folder);
    }

    // A symbolic link needs a right on Windows, a junction does not.
    private string AddLink(string link, string target)
    {
#if NETFRAMEWORK
        Assert.Skip($".NET Framework cannot read the target of a link: {link} to {target}.");
#else
        if (OperatingSystem.IsWindows())
        {
            new ExpressionContext(null, TestContext.Current.CancellationToken)
                .RunCommand("cmd.exe", "/c", "mklink", "/J", link, target).Should().NotBeNull();
        }
        else
        {
            Directory.CreateSymbolicLink(link, target);
        }
#endif
        _links.Add(link);
        return link;
    }
}
