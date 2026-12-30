namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitSubmoduleTests : IDisposable
{
    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    // The name puts its git folder below a folder "worktrees", where it must not look like a worktree.
    [Fact]
    public void A_submodule_in_a_worktree_is_a_repository_of_its_own()
    {
        _git.InitWithCommit();
        var folder = _git.AddSubmodule(_git.AddWorktree("abc-50", "one"), "worktrees/library");
        TestRepository.Git(folder, "checkout", "-b", "feature/library");

        _git.ReadBranch(folder).Should().Be("feature/library");
        _git.Open(folder).Read("~{worktree ?? none}").Should().Be("none");
        _git.Open(folder).Read("~{port(5000)}").Should().Be("5000");
    }
}
