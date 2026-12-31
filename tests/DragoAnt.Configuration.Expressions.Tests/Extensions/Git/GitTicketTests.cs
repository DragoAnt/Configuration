namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitTicketTests : IDisposable
{
    private const string None = "none";
    private const TicketStyle All = TicketStyle.Key | TicketStyle.Number | TicketStyle.Scope;

    private static readonly string[] Projects = ["ABC", "OPS"];

    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Theory]
    [InlineData("ABC-50", "ABC-50")]
    [InlineData("feature/ABC-50", "ABC-50")]
    [InlineData("feature/ABC-50-login", "ABC-50")]
    [InlineData("feature/ABC-50_x", "ABC-50")]
    [InlineData("feature/abc-50", "abc-50")]
    [InlineData("robin/feature/ABC-50/try-2", "ABC-50")]
    [InlineData("ABC-50/OPS-7", "ABC-50")]
    [InlineData("feature/ABC-50abc", None)]
    [InlineData("feature/ABC-50ü", None)]
    [InlineData("feature/ABC50", None)]
    [InlineData("feature/ABC-x", None)]
    [InlineData("feature/my-ABC-50", None)]
    [InlineData("feature/123-login", None)]
    [InlineData("feat(ABC-50)", None)]
    [InlineData("dependabot/nuget/x-1.2.3", None)]
    [InlineData("main", None)]
    public void A_key_is_at_the_start_or_after_a_slash(string branch, string ticket) => Read(branch).Should().Be(ticket);

    [Theory]
    [InlineData("feature/ABC-50", "ABC-50")]
    [InlineData("feature/ops-7-login", "ops-7")]
    [InlineData("net-11/OPS-7", "OPS-7")]
    [InlineData("feature/XYZ-50", None)]
    [InlineData("feature/ABCD-50", None)]
    [InlineData("release/beta-1", None)]
    [InlineData("fix/utf-8", None)]
    [InlineData("net-11", None)]
    [InlineData("dependabot/nuget/x-1.2.3", None)]
    [InlineData("main", None)]
    public void Only_the_keys_of_the_projects_are_found(string branch, string ticket) => Read(branch).Should().Be(ticket);

    [Fact]
    public void A_project_can_have_one_letter_or_a_digit()
    {
        Read("feature/x-1", git => git.TicketProjects = ["X"]).Should().Be("x-1");
        Read("feature/AB2-1", git => git.TicketProjects = ["AB2"]).Should().Be("AB2-1");
    }

    [Theory]
    [InlineData("123-login", "123")]
    [InlineData("feature/123-login", "123")]
    [InlineData("#123", "123")]
    [InlineData("feature/#123-login", "123")]
    [InlineData("gh-123", "123")]
    [InlineData("fix/GH-123_x", "123")]
    [InlineData("#123abc", None)]
    [InlineData("feature/123", None)]
    [InlineData("release/1.2", None)]
    [InlineData("release/2026-12", None)]
    [InlineData("feature/login-123", None)]
    [InlineData("feature/ABC-50", None)]
    [InlineData("dependabot/nuget/x-1.2.3", None)]
    [InlineData("main", None)]
    public void A_number_is_given_without_its_prefix(string branch, string ticket) =>
        Read(branch, git => git.TicketStyles = TicketStyle.Number).Should().Be(ticket);

    [Theory]
    [InlineData("fix(#123)", "123")]
    [InlineData("fix(123)", "123")]
    [InlineData("robin/fix(123)-login", "123")]
    [InlineData("fix(utf-8)/fix(123)", "123")]
    [InlineData("fix(utf-8)", None)]
    [InlineData("feat(ABC-50)", None)]
    [InlineData("feat(login)", None)]
    [InlineData("fix(123", None)]
    [InlineData("fix(123abc)", None)]
    [InlineData("(123)", None)]
    [InlineData("feature/123", None)]
    [InlineData("main", None)]
    public void Without_projects_a_scope_gives_only_a_number(string branch, string ticket) =>
        Read(branch, git => git.TicketStyles = TicketStyle.Scope).Should().Be(ticket);

    [Theory]
    [InlineData("feat(ABC-50)", "ABC-50")]
    [InlineData("robin/feat(ABC-50)-login", "ABC-50")]
    [InlineData("feat(OPS-7)", "OPS-7")]
    [InlineData("feat(#123)", "123")]
    [InlineData("feat(utf-8)", None)]
    [InlineData("feat(ABC-50", None)]
    [InlineData("feat(ABC-50abc)", None)]
    [InlineData("(ABC-50)", None)]
    [InlineData("feature/ABC-50", None)]
    public void With_projects_a_scope_also_gives_a_key(string branch, string ticket) => Read(branch, git =>
    {
        git.TicketStyles = TicketStyle.Scope;
        git.TicketProjects = Projects;
    }).Should().Be(ticket);

    [Theory]
    [InlineData("123-login/ABC-50", "ABC-50")]
    [InlineData("feat(ABC-50)/123-login", "123")]
    [InlineData("feat(ABC-50)", "ABC-50")]
    [InlineData("main", None)]
    public void The_first_style_of_the_enum_wins(string branch, string ticket) =>
        Read(branch, git => (git.TicketStyles, git.TicketProjects) = (All, Projects)).Should().Be(ticket);

    [Theory]
    [InlineData("")]
    [InlineData("ABC-")]
    [InlineData("2AB")]
    [InlineData("A B")]
    public void A_wrong_project_is_an_error_at_the_registration(string project)
    {
        var add = () => new ExpressionOptions().AddExtension<GitExtension>(git => git.TicketProjects = ["ABC", project]);

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"'{project}'").And.Contain("Fix: ").And.EndWith("#ticket-settings");
    }

    [Fact]
    public void No_ticket_and_no_branch_have_no_value()
    {
        const string noBranch = "the project is not in a git repository, or HEAD is detached";
        var noTicket = Open("hunter2").Fail("~{ticket}");
        noTicket.Should().Contain("~{ticket} has no value: the branch has no ticket").And
            .Contain("TicketStyles").And.Contain("TicketProjects").And.Contain("ConfigurationExpressions:GitBranch").And
            .Contain("??").And.NotContain("hunter2").And.EndWith("#no-value");

        Open(null).Fail("~{ticket}").Should().Contain($"has no value: {noBranch}");
        _git.Open(_git.AddFolder("app"), UseProjects).Fail("~{ticket}").Should().Contain($"has no value: {noBranch}");
    }

    [Fact]
    public void An_own_function_gets_the_ticket()
    {
        static void AddStand(GitExtension git)
        {
            UseProjects(git);
            git.AddFunc("stand", ctx => ctx.Ticket is { } id ? $"feature-{id.ToLowerInvariant()}" : null);
        }

        Open("feature/ABC-50", AddStand).Read("~{stand ?? dev}").Should().Be("feature-abc-50");
        Open("main", AddStand).Read("~{stand ?? dev}").Should().Be("dev");
        Open(null, AddStand).Read("~{stand ?? dev}").Should().Be("dev");
    }

    [Fact]
    public void A_format_changes_the_letters_of_the_ticket()
    {
        var values = Open("feature/Abc-50");

        values.Read("~{ticket} ~{ticket | lower} ~{ticket | upper}").Should().Be("Abc-50 abc-50 ABC-50");
    }

    [Fact]
    public void The_log_shows_the_ticket()
    {
        var values = Open("feature/ABC-50");

        values.Read("~{ticket}");

        values.Log.Should().ContainSingle().Which.Should().Contain("~{ticket} = ABC-50 ");
    }

    [Fact]
    public void An_own_function_with_the_name_ticket_is_a_conflict_that_a_schema_fixes()
    {
        var options = new ExpressionOptions().AddFunc("ticket", _ => "own");

        var add = () => options.AddExtension<GitExtension>();

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("'ticket' is used by AddFunc in").And.Contain("and Git").And.NotContain("'branch'");
        options.WithSchema("git", x => x.AddExtension<GitExtension>());
        options.Registry.TryGet("git:ticket", out _).Should().BeTrue();
    }

    private string? Read(string branch, Action<GitExtension>? configure = null) =>
        Open(branch, configure).Read($"~{{ticket ?? {None}}}");

    private static void UseProjects(GitExtension git) => git.TicketProjects = Projects;

    /// <summary>Opens a repository on this branch, or with a detached HEAD; the projects are set unless the test configures it.</summary>
    private LocalValues<GitExtension> Open(string? branch, Action<GitExtension>? configure = null)
    {
        _git.AddFolder("main", ".git");
        TestRepository.WriteHead(_git.Main, branch is null ? new string('a', 40) : $"ref: refs/heads/{branch}\n");
        return _git.Open(_git.Main, configure ?? UseProjects);
    }
}
