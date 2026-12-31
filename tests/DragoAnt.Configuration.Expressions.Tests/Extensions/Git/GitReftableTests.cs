namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitReftableTests : IDisposable
{
    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Fact]
    public void Reftable_is_read_with_git()
    {
        _git.SkipWithoutReftable();
        var folder = _git.InitWithCommit(options: "--ref-format=reftable");
        File.ReadAllText(Path.Combine(folder, ".git", "HEAD")).Should().Be(TestRepository.ReftableHead);
        TestRepository.Git(folder, "checkout", "-b", "feature/abc-50-ü;x");

        _git.ReadBranch(folder).Should().Be("feature/abc-50-ü;x");
        _git.ReadBranch(_git.AddWorktree("retail", "feature/retail")).Should().Be("feature/retail");
        TestRepository.Git(folder, "checkout", "--detach");
        _git.ReadBranch(folder).Should().BeNull();
    }

    [Fact]
    public void Reftable_without_a_commit_has_a_branch()
    {
        _git.SkipWithoutReftable();

        _git.ReadBranch(_git.Init(options: "--ref-format=reftable")).Should().Be("main");
    }

    [Fact]
    public void A_damaged_reftable_is_an_error()
    {
        _git.SkipWithoutReftable();
        var folder = _git.InitWithCommit(options: "--ref-format=reftable");
        File.WriteAllText(Path.Combine(folder, ".git", "reftable", "tables.list"), "hunter2.ref\n");

        _git.Open(folder).Fail("~{branch ?? dev}").Should().Contain("git cannot read the repository").And.Contain("git status");
    }

    [Fact]
    public void A_tag_with_the_same_name_does_not_change_the_branch()
    {
        _git.SkipWithoutReftable();
        var folder = _git.InitWithCommit(options: "--ref-format=reftable");
        TestRepository.Git(folder, "tag", "main");

        _git.Open(folder).Read("~{branch}").Should().Be("main");
    }

    [Fact]
    public void Reftable_that_is_not_on_a_branch_has_no_value()
    {
        _git.SkipWithoutReftable();
        var folder = _git.InitWithCommit(options: "--ref-format=reftable");
        TestRepository.Git(folder, "symbolic-ref", "HEAD", "refs/remotes/origin/main");

        _git.Open(folder).Read("~{branch ?? dev}").Should().Be("dev");
    }

    [Fact]
    public void Git_is_asked_only_for_reftable()
    {
        var folder = _git.Init();
        var asked = new List<string>();

        GitHeadReader.ReadBranch(folder, Ask).Should().Be("main");
        asked.Should().BeEmpty();

        TestRepository.WriteHead(folder, TestRepository.ReftableHead);
        GitHeadReader.ReadBranch(folder, Ask).Should().Be("answer");
        asked.Should().Equal(Path.Combine(RealPath.Of(folder), ".git"));

        string Ask(string gitFolder)
        {
            asked.Add(gitFolder);
            return "refs/heads/answer";
        }
    }

    [Fact]
    public void A_repository_that_git_cannot_read_is_an_error()
    {
        var folder = _git.Init();
        TestRepository.Git(folder, "config", "core.repositoryFormatVersion", "1");
        TestRepository.Git(folder, "config", "extensions.hunter2", "true");
        TestRepository.WriteHead(folder, TestRepository.ReftableHead);

        _git.Open(folder).Fail("~{branch ?? dev}").Should().Contain("git cannot read the repository").And.Contain("git status");
    }
}
