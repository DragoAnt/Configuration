namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitErrorTests : IDisposable
{
    private const string Secret = LocalValues<GitExtension>.Secret;

    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Fact]
    public void A_git_file_that_points_to_nothing_is_an_error()
    {
        _git.Init();
        var folder = _git.AddFolder("main", "app");
        File.WriteAllText(Path.Combine(folder, ".git"), "gitdir: ../hunter2\n");

        _git.Open(folder).Fail("~{branch ?? dev}").Should()
            .Contain("points to a folder that is not a repository").And.Contain("git worktree repair");
        _git.Open(folder).Fail("~{worktree ?? dev}").Should().Contain("points to a folder that is not a repository");
        _git.Open(folder).Fail("~{port(5000) ?? 1}").Should().Contain("points to a folder that is not a repository");
    }

    [Fact]
    public void A_git_file_with_another_text_is_an_error()
    {
        var folder = _git.AddFolder("app");

        foreach (var text in new[] { Secret, "gitdir: hunter2\0" })
        {
            File.WriteAllText(Path.Combine(folder, ".git"), text);
            _git.Open(folder).Fail("~{branch ?? dev}").Should().Contain("the .git file has a wrong format");
        }
    }

    [Fact]
    public void A_worktree_without_its_repository_is_an_error()
    {
        var main = _git.InitWithCommit();
        var folder = _git.AddWorktree("abc-50", "one");
        File.WriteAllText(Path.Combine(main, ".git", "worktrees", "abc-50", "commondir"), "../../hunter2\n");

        _git.Open(folder).Fail("~{branch ?? dev}").Should().Contain("points to a folder that is not a repository");
        _git.Open(folder).Fail("~{worktree ?? dev}").Should().Contain("points to a folder that is not a repository");
    }

    [Fact]
    public void A_zero_character_in_commondir_is_an_error()
    {
        var main = _git.InitWithCommit();
        var folder = _git.AddWorktree("abc-50", "one");
        File.WriteAllText(Path.Combine(main, ".git", "worktrees", "abc-50", "commondir"), "../..\0");

        _git.Open(folder).Fail("~{branch ?? dev}").Should().Contain("points to a folder that is not a repository");
    }

    [Fact]
    public void A_head_with_another_text_is_an_error()
    {
        var folder = _git.Init();

        foreach (var head in new[] { Secret, "ref: hunter2", "", "ref: refs/heads/\n" })
        {
            TestRepository.WriteHead(folder, head);
            _git.Open(folder).Fail("~{branch ?? dev}").Should().Contain("the HEAD file has a wrong format");
        }
    }

    [Fact]
    public void A_head_that_is_locked_is_an_error()
    {
        var folder = _git.Init();
        using var locked = new FileStream(Path.Combine(folder, ".git", "HEAD"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        _git.Open(folder).Fail("~{branch ?? dev}").Should().Contain("a file of the repository cannot be read");
    }

    [Fact]
    public void Without_an_absolute_content_root_it_is_an_error()
    {
        foreach (var text in new[] { "~{branch ?? dev}", "~{worktree ?? dev}", "~{port(5000) ?? 1}" })
        {
            _git.Open(null).Fail(text).Should().Contain("the content root is not set").And.Contain("o.ContentRoot");
            _git.Open(Secret).Fail(text).Should().Contain("not an absolute path").And.Contain("o.ContentRoot");
        }
    }

    [Fact]
    public void A_content_root_that_does_not_exist_is_an_error_with_its_name()
    {
        var root = Path.Combine(_git.AddFolder("app"), "missing");

        foreach (var text in new[] { "~{branch ?? dev}", "~{worktree ?? dev}", "~{port(5000) ?? 1}" })
        {
            _git.Open(root).Fail(text).Should()
                .Contain($"the content root '{root}' is not an existing folder").And.Contain("o.ContentRoot");
        }
    }

    [Fact]
    public void An_error_is_not_kept_by_the_extension()
    {
        var folder = _git.Init();
        var values = _git.Open(folder, git => git.AddFunc("stand", ctx => ctx.Branch));
        TestRepository.WriteHead(folder, Secret);
        values.Fail("~{branch}");

        TestRepository.WriteHead(folder, "ref: refs/heads/feature/abc-50\n");

        values.Read("~{stand}").Should().Be("feature/abc-50");
    }
}
