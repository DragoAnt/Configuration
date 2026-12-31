using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Tests that change the variables of git in the test process run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GitProcessVariables
{
    public const string Name = "GIT_DIR";
}

/// <summary>The ticket of the last commit, with settings and variables of git that change what the command answers.</summary>
[Collection(GitProcessVariables.Name)]
public sealed class GitForeignSettingsTests : IDisposable
{
    private const string Text = "~{ticket ?? none}";

    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Fact]
    public void Variables_of_a_hook_do_not_lead_to_the_commit_of_another_repository()
    {
        var folder = InitWithCommit("main", "ABC-50 Add the login");
        var other = Path.Combine(InitWithCommit("other", "ABC-7 Add the logout"), ".git");
        using var gitDir = new ProcessVariable("GIT_DIR", other);
        using var index = new ProcessVariable("GIT_INDEX_FILE", Path.Combine(other, "index"));

        Read(folder).Should().Be("ABC-50");
    }

    [Fact]
    public void Variables_of_a_hook_do_not_change_the_branch_of_a_reftable_repository()
    {
        _git.SkipWithoutReftable();
        var folder = _git.InitWithCommit("main", "--ref-format=reftable");
        var other = Path.Combine(_git.InitWithCommit("other", "--ref-format=reftable", "-b", "wrong"), ".git");
        using var gitDir = new ProcessVariable("GIT_DIR", other);
        using var common = new ProcessVariable("GIT_COMMON_DIR", other);

        _git.Open(folder).Read("~{branch}").Should().Be("main");
    }

    [Fact]
    public void A_repository_that_git_refuses_is_an_error_and_not_a_missing_ticket()
    {
        var folder = InitWithCommit("main", "ABC-50 Add the login");
        // The tests of git itself use it: every repository looks like the one of another user.
        using var variable = new ProcessVariable("GIT_TEST_ASSUME_DIFFERENT_OWNER", "1");

        _git.Open(folder, UseCommit).Fail(Text).Should().Contain("git cannot read the last commit").And.Contain("git log -1");
    }

    [Fact]
    public void A_folder_without_a_repository_has_no_commit_and_no_error()
    {
        _git.SkipInsideRepository();

        new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConfigurationExpressions:GitBranch", "main"), new("Db", Text)])
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.ContentRoot = _git.AddFolder("app");
                o.FunctionTimeout = RealCommand.Timeout;
                o.AddExtension<GitExtension>(UseCommit);
            })
            .Build()["Db"].Should().Be("none");
    }

    [Fact]
    public void A_check_of_signatures_is_not_a_part_of_the_subject()
    {
        var folder = InitWithCommit("main", "First");
        TestRepository.Git(folder, "config", "log.showSignature", "true");
        var file = Path.Combine(folder, "commit.txt");
        File.WriteAllText(file, """
            tree 4b825dc642cb6eb9a060e54bf8d69288fbee4904
            author Robin Poe <robin.poe@contoso.example> 1700000000 +0545
            committer Robin Poe <robin.poe@contoso.example> 1700000000 +0545
            gpgsig -----BEGIN SSH SIGNATURE-----
             U1NIU0lHAAAAAQ==
             -----END SSH SIGNATURE-----

            ABC-50 Add the login

            """.Replace("\r\n", "\n"));
        TestRepository.Git(folder, "update-ref", "HEAD", Ask(folder, "hash-object", "-t", "commit", "-w", file));

        Read(folder).Should().Be("ABC-50");
    }

    [Theory]
    [InlineData("ISO-8859-1")]
    [InlineData("UTF-16")]
    public void The_encoding_of_the_log_does_not_change_the_subject(string encoding)
    {
        var folder = InitWithCommit("main", "ABC-50 Größe");
        TestRepository.Git(folder, "config", "i18n.logOutputEncoding", encoding);

        Read(folder).Should().Be("ABC-50");
    }

    private static void UseCommit(GitExtension git) => (git.TicketProjects, git.TicketFromCommit) = (["ABC"], true);

    private static string Ask(string folder, params string[] arguments) =>
        new ExpressionContext(folder, TestContext.Current.CancellationToken).RunCommand("git", arguments)!;

    private string? Read(string folder) => _git.Open(folder, UseCommit).Read(Text);

    private string InitWithCommit(string name, string message)
    {
        var folder = _git.Init(name);
        TestRepository.Git(folder, "commit", "--allow-empty", "-m", message);
        return folder;
    }
}
