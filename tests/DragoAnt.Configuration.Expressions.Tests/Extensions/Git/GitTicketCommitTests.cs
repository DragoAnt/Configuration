namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitTicketCommitTests : IDisposable
{
    private const string Text = "~{ticket ?? none}";

    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Theory]
    [InlineData(TicketStyle.Key, "ABC-50 Add the login", "ABC-50")]
    [InlineData(TicketStyle.Key, "ABC-50: add the login", "ABC-50")]
    [InlineData(TicketStyle.Key, "[ABC-50] Add the login", "ABC-50")]
    [InlineData(TicketStyle.Key, "ABC-50abc", null)]
    [InlineData(TicketStyle.Key, "Write the file in utf-8", null)]
    [InlineData(TicketStyle.Key, "Merge branch 'feature/ABC-50'", null)]
    [InlineData(TicketStyle.Key, "Merge feature/ABC-50 into main", null)]
    [InlineData(TicketStyle.Number, "#123 Add the login", "123")]
    [InlineData(TicketStyle.Number, "gh-123: add the login", "123")]
    [InlineData(TicketStyle.Number, "Add the login (#123)", null)]
    [InlineData(TicketStyle.Number, "404-page has a link", null)]
    [InlineData(TicketStyle.Scope, "feat(ABC-50): add the login", "ABC-50")]
    [InlineData(TicketStyle.Scope, "feat(ABC-50)!: add the login", "ABC-50")]
    [InlineData(TicketStyle.Scope, "fix(#123)", "123")]
    [InlineData(TicketStyle.Scope, "feat(login): add the page", null)]
    [InlineData(TicketStyle.Scope, "Call the method(ABC-50)", null)]
    public void The_id_is_at_the_start_of_the_subject(TicketStyle style, string subject, string? ticket) =>
        new TicketFinder { Style = style, Projects = ["ABC", "UTF"] }.InSubject(subject).Should().Be(ticket);

    [Fact]
    public void The_last_commit_counts_only_when_it_is_allowed_and_the_branch_has_no_ticket()
    {
        var folder = InitWithCommit("OPS-7 Add the login");

        _git.Open(folder, UseProjects).Read(Text).Should().Be("none");
        _git.Open(folder, ReadCommit).Read(Text).Should().Be("OPS-7");
        TestRepository.Git(folder, "checkout", "-b", "feature/ABC-50");
        _git.Open(folder, ReadCommit).Read(Text).Should().Be("ABC-50");
    }

    [Fact]
    public void The_pattern_reads_the_commit_too()
    {
        var folder = InitWithCommit("Add the login, task 50");

        _git.Open(folder, git =>
        {
            git.TicketFromCommit = true;
            git.TicketPattern = "task (?<ticket>[0-9]+)";
        }).Read(Text).Should().Be("50");
    }

    [Fact]
    public void Only_the_subject_of_the_commit_is_read()
    {
        var folder = InitWithCommit("Add the login\n\nABC-50 is in the body");

        _git.Open(folder, ReadCommit).Read(Text).Should().Be("none");
    }

    [Fact]
    public void Without_a_branch_the_commit_is_not_read()
    {
        var folder = InitWithCommit("OPS-7 Add the login");
        TestRepository.Git(folder, "checkout", "--detach");

        _git.Open(folder, ReadCommit).Read(Text).Should().Be("none");
    }

    [Fact]
    public void A_repository_without_a_commit_has_no_value() =>
        _git.Open(_git.Init(), ReadCommit).Read(Text).Should().Be("none");

    [Fact]
    public void The_commit_is_read_once()
    {
        var folder = InitWithCommit("OPS-7 Add the login");
        var values = _git.Open(folder, git =>
        {
            ReadCommit(git);
            git.AddFunc("stand", ctx => ctx.Ticket);
        });
        values.Read(Text).Should().Be("OPS-7");

        Commit(folder, "OPS-8 Add the logout");

        values.Read("~{stand}").Should().Be("OPS-7");
    }

    private static void UseProjects(GitExtension git) => git.TicketProjects = ["ABC", "OPS"];

    private static void ReadCommit(GitExtension git)
    {
        UseProjects(git);
        git.TicketFromCommit = true;
    }

    private static void Commit(string folder, string message) =>
        TestRepository.Git(folder, "commit", "--allow-empty", "-m", message);

    private string InitWithCommit(string message)
    {
        var folder = _git.Init();
        Commit(folder, message);
        return folder;
    }
}
