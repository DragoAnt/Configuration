namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitTicketPatternTests : IDisposable
{
    private const string Slow = "^(?<ticket>(a|aa)+)$";

    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Theory]
    [InlineData("task_50_login", "50")]
    [InlineData("feature/task_7", "7")]
    [InlineData("task_", "none")]
    [InlineData("feature/ABC-50", "none")]
    [InlineData("main", "none")]
    public void An_own_pattern_replaces_the_styles_and_the_projects(string branch, string ticket) => Open(branch, git =>
    {
        git.TicketStyles = TicketStyle.Key;
        git.TicketProjects = ["ABC"];
        git.TicketPattern = "task_(?<ticket>[0-9]*)";
    }).Read("~{ticket ?? none}").Should().Be(ticket);

    [Fact]
    public void Without_a_pattern_the_styles_count_again() => Open("feature/ABC-50", git =>
    {
        git.TicketProjects = ["ABC"];
        git.TicketPattern = "task_(?<ticket>[0-9]+)";
        git.TicketPattern = null;
    }).Read("~{ticket}").Should().Be("ABC-50");

    [Theory]
    [InlineData("")]
    [InlineData("ABC-[0-9]+")]
    [InlineData("(ABC-[0-9]+)")]
    [InlineData("(?<Ticket>ABC-[0-9]+)")]
    [InlineData("(?<ticket>ABC-[0-9]+")]
    public void A_pattern_without_the_group_is_an_error_at_the_registration(string pattern)
    {
        var add = () => new ExpressionOptions().AddExtension<GitExtension>(git => git.TicketPattern = pattern);

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"'{pattern}'").And.Contain("(?<ticket>").And.Contain("Fix: ").And.EndWith("#ticket-settings");
    }

    [Fact]
    public void A_pattern_that_takes_too_long_is_an_error_that_a_fallback_does_not_hide()
    {
        var values = Open($"{new string('a', 80)}!", git => git.TicketPattern = Slow);

        values.Fail("~{ticket ?? dev}").Should().Contain("TicketPattern took longer than 1 s");
    }

    private LocalValues<GitExtension> Open(string branch, Action<GitExtension> configure)
    {
        _git.AddFolder("main", ".git");
        TestRepository.WriteHead(_git.Main, $"ref: refs/heads/{branch}\n");
        return _git.Open(_git.Main, configure);
    }
}
