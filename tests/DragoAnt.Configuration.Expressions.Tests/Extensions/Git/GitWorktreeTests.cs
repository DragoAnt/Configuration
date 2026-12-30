namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitWorktreeTests : IDisposable
{
    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Fact]
    public void The_names_are_the_names_in_a_value()
    {
        GitExtension.Names.Branch.Should().Be("branch");
        GitExtension.Names.Worktree.Should().Be("worktree");
        GitExtension.Names.Port.Should().Be("port");
    }

    [Fact]
    public void A_worktree_gives_the_name_that_git_uses()
    {
        _git.InitWithCommit();
        var first = _git.AddWorktree("abc-50", "one");
        var second = _git.AddWorktree(Path.Combine("next", "abc-50"), "two");

        _git.Open(first).Read("~{worktree}").Should().Be("abc-50");
        _git.Open(_git.AddFolder("abc-50", "src")).Read("~{worktree}").Should().Be("abc-50");
        _git.Open(second).Read("~{worktree}").Should().Be("abc-501", "git adds a number to a name that is used");
    }

    [Fact]
    public void The_main_checkout_has_no_worktree()
    {
        var folder = _git.InitWithCommit();
        _git.AddWorktree("abc-50", "one");

        _git.Open(folder).Read("~{worktree ?? none}").Should().Be("none");
        _git.Open(folder).Fail("~{worktree}").Should().Contain("has no value");
    }

    [Fact]
    public void Without_a_repository_there_is_no_worktree() =>
        _git.Open(_git.AddFolder("app")).Read("~{worktree ?? none}").Should().Be("none");

    [Fact]
    public void The_worktree_is_read_once()
    {
        _git.InitWithCommit();
        var folder = _git.AddWorktree("abc-50", "one");
        var values = _git.Open(folder);
        values.Read("~{worktree}").Should().Be("abc-50");

        File.Delete(Path.Combine(folder, ".git"));

        values.Read("~{port(5000)}").Should().Be("8830");
        _git.Open(folder).Read("~{port(5000)}").Should().Be("5000");
    }
}
