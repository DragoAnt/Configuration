using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The style of a key needs the projects of the team: without them <c>release/beta-1</c> would have a ticket.</summary>
public sealed class GitTicketProjectsTests
{
    private const string Branch = "ConfigurationExpressions:GitBranch";

    [Theory]
    [InlineData("~{ticket}", TicketStyle.Key)]
    [InlineData("~{ticket ?? dev}", TicketStyle.Key)]
    [InlineData("~{stand ?? dev}", TicketStyle.Key)]
    [InlineData("~{ticket ?? dev}", TicketStyle.Key | TicketStyle.Number)]
    [InlineData("~{ticket ?? dev}", TicketStyle.Key | TicketStyle.Number | TicketStyle.Scope)]
    public void A_key_without_projects_is_an_error_that_no_fallback_hides(string text, TicketStyle styles)
    {
        foreach (var branch in new[] { "release/beta-1", "feature/ABC-50", "main" })
        {
            var root = Build(branch, text, git =>
            {
                git.TicketStyles = styles;
                git.FallbackOnFailure = true;
                git.AddFunc("stand", ctx => ctx.Ticket)
                    .AddFallback("stand", _ => "code")
                    .AddFallback(GitExtension.Names.Ticket, _ => "code");
            });

            var read = () => root["Db"];
            read.Should().Throw<ExpressionException>().Which.Code.Should().Be("ticket-settings");
            var verify = root.VerifyExpressions;
            var error = verify.Should().Throw<ExpressionException>().Which;
            error.Keys.Should().Equal("Db");
            error.Message.Should().StartWith("Db: ").And.Contain("""git.TicketProjects = ["ABC"]""").And
                .Contain("Fix: ").And.EndWith("#ticket-settings");
        }
    }

    [Fact]
    public void Without_a_branch_the_missing_projects_are_an_error_too()
    {
        using var folder = new TempFolder();

        var error = Fail(new ConfigurationBuilder()
            .AddInMemoryCollection([new("Db", "~{ticket ?? dev}")])
            .AddExpressions(ExpressionMode.Expand, o => o.AddExtension<GitExtension>().ContentRoot = folder.Path)
            .Build());

        error.Code.Should().Be("ticket-settings");
    }

    [Fact]
    public void An_empty_list_of_projects_is_no_list() =>
        Fail(Build("feature/ABC-50", "~{ticket}", git => git.TicketProjects = [])).Code.Should().Be("ticket-settings");

    [Theory]
    [InlineData(TicketStyle.Number, "123-login", "123")]
    [InlineData(TicketStyle.Scope, "fix(#123)", "123")]
    [InlineData(TicketStyle.Scope, "fix(utf-8)", "dev")]
    [InlineData(TicketStyle.Number | TicketStyle.Scope, "release/beta-1", "dev")]
    public void The_other_styles_need_no_projects(TicketStyle styles, string branch, string ticket) =>
        Read(branch, git => git.TicketStyles = styles).Should().Be(ticket);

    [Fact]
    public void A_pattern_needs_no_projects() =>
        Read("task_50", git => git.TicketPattern = "task_(?<ticket>[0-9]+)").Should().Be("50");

    [Fact]
    public void The_other_functions_need_no_projects() => Build("release/beta-1", "~{branch}", _ => { }).VerifyExpressions();

    private static string? Read(string branch, Action<GitExtension> configure)
    {
        var root = Build(branch, "~{ticket ?? dev}", configure);
        root.VerifyExpressions();
        return root["Db"];
    }

    private static ExpressionException Fail(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        return verify.Should().Throw<ExpressionException>().Which;
    }

    private static IConfigurationRoot Build(string branch, string text, Action<GitExtension> configure) => new ConfigurationBuilder()
        .AddInMemoryCollection([new(Branch, branch), new("Db", text)])
        .AddExpressions(ExpressionMode.Expand, o => o.AddExtension(configure))
        .Build();
}
