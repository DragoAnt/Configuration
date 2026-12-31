using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The branch from the configuration, for a container and for CI.</summary>
public sealed class GitVariableTests : IDisposable
{
    private const string Key = "ConfigurationExpressions:GitBranch";

    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Fact]
    public void The_setting_wins_over_the_head() =>
        Build(_git.Init(), null, (Key, "feature/abc-50"), ("Db", "~{branch}"))["Db"].Should().Be("feature/abc-50");

    [Fact]
    public void The_setting_needs_no_repository_and_no_content_root() =>
        Build(null, null, (Key, "feature/abc-50"), ("Db", "~{branch}"))["Db"].Should().Be("feature/abc-50");

    [Fact]
    public void The_setting_gives_the_ticket_and_the_context_too()
    {
        var root = Build(
            null,
            o => o.AddExtension<GitExtension>(git =>
            {
                git.TicketProjects = ["ABC"];
                git.AddFunc("stand", ctx => ctx.Branch?.ToUpperInvariant());
            }),
            (Key, "feature/ABC-50"),
            ("Id", "~{ticket}"),
            ("Stand", "~{stand}"));

        root["Id"].Should().Be("ABC-50");
        root["Stand"].Should().Be("FEATURE/ABC-50");
    }

    [Fact]
    public void The_last_commit_needs_a_content_root()
    {
        var root = Build(
            null,
            o => o.AddExtension<GitExtension>(git => (git.TicketProjects, git.TicketFromCommit) = (["ABC"], true)),
            (Key, "main"),
            ("Db", "~{ticket ?? dev}"));

        Fail(root).Message.Should().Contain("the content root is not set");
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void An_empty_setting_is_ignored(string? branch) =>
        Build(_git.Init(), null, (Key, branch), ("Db", "~{branch}"))["Db"].Should().Be("main");

    [Theory]
    [InlineData("~{branch}", "ConfigurationExpressions")]
    [InlineData("~{ticket}", "ConfigurationExpressions")]
    [InlineData("~{co:branch}", "ConfigurationExpressions")]
    [InlineData("~{branch}", "Contoso:Expressions")]
    public void Without_a_branch_the_error_names_the_setting_and_the_reasons(string text, string section)
    {
        var root = Build(
            _git.AddFolder("app"),
            o => o.AddExtension<GitExtension>(UseProjects).WithSchema("co", x => x.AddExtension<GitExtension>()).SectionName = section,
            ("Db", text));

        Fail(root).Message.Should()
            .StartWith($"Db: {text} has no value: the project is not in a git repository, or HEAD is detached, as in many builds.").And
            .Contain($"Fix: set {section}:GitBranch (as an environment variable: {section.Replace(":", "__")}__GitBranch), ").And
            .Contain("??").And.EndWith("#no-value");
    }

    [Fact]
    public void An_own_function_without_a_branch_gets_the_general_error() =>
        Fail(Build(
            _git.AddFolder("app"),
            o => o.AddExtension<GitExtension>(git => git.AddFunc("stand", ctx => ctx.Branch)),
            ("Db", "~{stand}"))).Message.Should().Contain("~{stand} has no value.").And.NotContain("GitBranch");

    [Fact]
    public void The_old_variable_is_not_read()
    {
        using var variable = new ProcessVariable("DA_EXPRESSIONS_GIT_BRANCH", "wrong");

        Build(_git.Init(), null, ("Db", "~{branch}"))["Db"].Should().Be("main");
    }

    [Fact]
    public void An_environment_variable_gives_the_branch_in_the_chosen_section()
    {
        var section = $"Contoso{Guid.NewGuid():N}";
        using var variable = new ProcessVariable($"{section}__GitBranch", "feature/abc-50");

        var root = new ConfigurationBuilder()
            .AddInMemoryCollection([new(Key, "wrong"), new("Db", "~{branch}")])
            .AddEnvironmentVariables()
            .AddExpressions(ExpressionMode.Expand, o => o.AddExtension<GitExtension>().SectionName = section)
            .Build();

        root["Db"].Should().Be("feature/abc-50");
    }

    [Fact]
    public void The_setting_can_have_an_expression() =>
        Build(
            null,
            null,
            (Key, "feature/~{var(id)}"),
            ("ConfigurationExpressions:Vars:id", "abc-50"),
            ("Db", "~{branch}"))["Db"].Should().Be("feature/abc-50");

    [Theory]
    [InlineData("~{branch}")]
    [InlineData("~{branch ?? main}")]
    [InlineData("~{ticket}")]
    [InlineData("~{config(Db)}")]
    public void A_setting_that_reads_the_branch_is_an_error_and_no_endless_loop(string text)
    {
        var root = Build(_git.Init(), o => o.AddExtension<GitExtension>(UseProjects), (Key, text), ("Db", "~{branch ?? x}"));

        Fail(root).Message.Should().Contain(Key);
        var verify = root.VerifyExpressions;
        verify.Should().Throw<ExpressionException>().Which.Message.Should().Contain(Key);
    }

    [Fact]
    public void A_wrong_setting_is_an_error_of_its_own_key()
    {
        var root = Build(null, null, (Key, "~{env"), ("Db", "~{branch ?? x}"));

        Fail(root).Keys.Should().Equal(Key);
    }

    [Fact]
    public void A_setting_in_a_later_source_is_an_error()
    {
        var builder = Add(_git.Init(), null, (Key, "a"), ("Db", "~{branch}"));
        builder.AddInMemoryCollection([new(Key, "b")]);
        var root = builder.Build();

        root["Db"].Should().Be("a");

        var verify = root.VerifyExpressions;
        var error = verify.Should().Throw<ExpressionException>().Which;
        error.Keys.Should().Equal(Key);
        error.Message.Should().EndWith("#later-override");
    }

    [Fact]
    public void A_preset_can_change_the_setting() =>
        Build(
            null,
            o => o.UsePresets(),
            (Key, "main"),
            ("ConfigurationExpressions:Preset", "stage"),
            ($"ConfigurationExpressions:Presets:stage:{Key}", "stage-1"),
            ("Db", "~{branch}"))["Db"].Should().Be("stage-1");

    [Theory]
    [InlineData("~{branch}", Key)]
    [InlineData("~{branch}", "ConfigurationExpressions:Vars:name")]
    [InlineData("~{ticket ?? stage}", Key)]
    public void A_preset_that_the_branch_chooses_cannot_change_the_branch_at_any_read(string choice, string changed)
    {
        var root = Build(
            null,
            o => o.UsePresets().AddExtension<GitExtension>(UseProjects),
            (Key, "~{var(name)}"),
            ("ConfigurationExpressions:Vars:name", "stage"),
            ("ConfigurationExpressions:Preset", choice),
            ($"ConfigurationExpressions:Presets:stage:{changed}", "other"),
            ("Db", "x"));

        Fail(root).Message.Should().EndWith("#preset-key");
        Fail(root).Message.Should().EndWith("#preset-key", "the branch is now kept, and the mistake is still there");
    }

    private static void UseProjects(GitExtension git) => git.TicketProjects = ["ABC"];

    private static ExpressionException Fail(IConfiguration root)
    {
        var read = () => root["Db"];
        return read.Should().Throw<ExpressionException>().Which;
    }

    private static IConfigurationRoot Build(
        string? contentRoot,
        Action<ExpressionOptions>? configure,
        params (string Key, string? Value)[] values) => Add(contentRoot, configure, values).Build();

    private static IConfigurationBuilder Add(
        string? contentRoot,
        Action<ExpressionOptions>? configure,
        params (string Key, string? Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
        .AddExpressions(ExpressionMode.Expand, o =>
        {
            o.ContentRoot = contentRoot;
            o.FunctionTimeout = RealCommand.Timeout;
            o.AddExtension<GitExtension>();
            configure?.Invoke(o);
        });
}
