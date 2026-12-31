using System.Data.Common;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitBranchTests : IDisposable
{
    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Fact]
    public void A_normal_checkout_gives_its_branch()
    {
        var folder = _git.InitWithCommit();
        TestRepository.Git(folder, "checkout", "-b", "feature/abc-50");

        _git.ReadBranch(folder).Should().Be("feature/abc-50");
    }

    [Fact]
    public void A_subfolder_belongs_to_the_repository()
    {
        _git.Init();

        _git.ReadBranch(_git.AddFolder("main", "src", "app")).Should().Be("main");
    }

    [Fact]
    public void Dots_in_the_content_root_do_not_lead_into_another_repository()
    {
        _git.Init();
        _git.AddFolder("other");
        var folder = Path.Combine(_git.AddFolder("main", "src"), "..", "..", "other");

        _git.Open(folder).Read("~{branch ?? dev}").Should().Be("dev");
    }

    [Fact]
    public void A_worktree_gives_its_own_branch()
    {
        _git.InitWithCommit();

        _git.ReadBranch(_git.AddWorktree("abc-50", "feature/abc-50")).Should().Be("feature/abc-50");
    }

    [Fact]
    public void A_detached_head_has_no_value()
    {
        var folder = _git.InitWithCommit();
        TestRepository.Git(folder, "checkout", "--detach");

        _git.ReadBranch(folder).Should().BeNull();
        _git.Open(folder).Fail("~{branch}").Should().Contain("has no value");
        _git.Open(folder, git =>
        {
            git.TicketProjects = ["ABC"];
            git.AddFunc("stand", ctx => ctx.Branch is null && ctx.Ticket is null && ctx.Worktree is null ? "none" : "some");
        }).Read("~{stand}").Should().Be("none");
    }

    [Fact]
    public void A_repository_without_a_commit_has_a_branch() => _git.ReadBranch(_git.Init()).Should().Be("main");

    [Fact]
    public void No_repository_has_no_value() => _git.ReadBranch(_git.AddFolder("app")).Should().BeNull();

    [Fact]
    public void An_empty_git_folder_is_not_a_repository()
    {
        _git.Init();
        _git.AddFolder("main", "app", ".git");

        _git.ReadBranch(_git.Folder("main", "app")).Should().Be("main");
    }

    [Fact]
    public void A_bare_repository_gives_its_branch()
    {
        var folder = _git.Init(options: "--bare");

        _git.ReadBranch(folder).Should().Be("main");
        _git.ReadBranch(_git.AddFolder("main", "app")).Should().Be("main");
    }

    [Fact]
    public void A_folder_with_only_a_head_file_is_not_a_repository()
    {
        _git.Init();
        File.WriteAllText(Path.Combine(_git.AddFolder("main", "app"), "HEAD"), "ref: refs/heads/wrong\n");

        _git.ReadBranch(_git.Folder("main", "app")).Should().Be("main");
    }

    [Theory]
    [InlineData("commondir")]
    [InlineData("CommonDir")]
    public void A_folder_named_commondir_does_not_stop_the_search(string name)
    {
        _git.Init();
        _git.AddFolder("main", "app", name);

        _git.ReadBranch(_git.Folder("main", "app")).Should().Be("main");
        _git.ReadBranch(_git.AddFolder("main", "app", "src")).Should().Be("main");
    }

    [Fact]
    public void A_commondir_folder_inside_a_repository_is_ignored()
    {
        var folder = _git.Init();
        _git.AddFolder("main", ".git", "commondir");

        _git.Open(folder).Read("~{branch}").Should().Be("main");
    }

    [Fact]
    public void A_commondir_file_without_a_head_is_not_read()
    {
        _git.Init();
        var folder = _git.AddFolder("main", "app");
        using var locked = new FileStream(
            Path.Combine(folder, "commondir"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

        _git.Open(folder).Read("~{branch}").Should().Be("main");
    }

    [Fact]
    public void A_head_that_is_not_a_branch_has_no_value()
    {
        var folder = _git.Init();
        TestRepository.WriteHead(folder, "ref: refs/remotes/origin/main\n");

        _git.Open(folder).Read("~{branch ?? dev}").Should().Be("dev");
    }

    [Fact]
    public void A_branch_with_special_characters_comes_back_whole()
    {
        const string branch = "feature/abc-50-ü;x";
        var folder = _git.InitWithCommit();
        TestRepository.Git(folder, "checkout", "-b", branch);

        _git.ReadBranch(folder).Should().Be(branch);
        var text = _git.Open(folder).Read("Server=db;Database=~{branch | conn};Timeout=5");
        new DbConnectionStringBuilder { ConnectionString = text }["Database"].Should().Be(branch);
    }

    [Fact]
    public void The_branch_is_read_once()
    {
        var folder = _git.InitWithCommit();
        var values = _git.Open(folder, git => git.AddFunc("stand", ctx => ctx.Branch));
        values.Read("~{branch}").Should().Be("main");

        TestRepository.Git(folder, "checkout", "-b", "feature/abc-50");

        values.Read("~{branch} ~{stand}").Should().Be("main main");
        _git.Open(folder).Read("~{branch}").Should().Be("feature/abc-50");
    }

    [Fact]
    public void A_function_can_use_the_context_of_the_engine()
    {
        var folder = _git.AddFolder("app");

        _git.Open(folder, git => git.AddFunc("root", ctx => ctx.ContentRoot)).Read("~{root}").Should().Be(folder);
    }

    [Fact]
    public void The_log_shows_the_branch()
    {
        var values = _git.Open(_git.Init());

        values.Read("~{branch}");

        values.Log.Should().ContainSingle().Which.Should().Contain("~{branch} = main ");
    }
}
