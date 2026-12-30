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
    public void Git_is_asked_only_for_reftable()
    {
        var folder = _git.Init();
        var asked = new List<string>();

        GitHeadReader.ReadBranch(folder, Ask).Should().Be("main");
        asked.Should().BeEmpty();

        TestRepository.WriteHead(folder, TestRepository.ReftableHead);
        GitHeadReader.ReadBranch(folder, Ask).Should().Be("answer");
        asked.Should().Equal(Path.Combine(folder, ".git"));

        string Ask(string gitFolder)
        {
            asked.Add(gitFolder);
            return "answer";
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
