using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Environment variables that the application does not know must not stop it.</summary>
public sealed class ForeignKeyTests
{
    private const string Vars = "ConfigurationExpressions:Vars";
    private const string Message = "CI_COMMIT_MESSAGE";

    private readonly RecordingLoggerProvider _log = new();
    private int _runs;

    public static TheoryData<bool, ExpressionMode> Builders => new()
    {
        { true, ExpressionMode.Expand },
        { true, ExpressionMode.Verify },
        { false, ExpressionMode.Expand },
        { false, ExpressionMode.Verify },
    };

    [Theory]
    [MemberData(nameof(Builders))]
    public void A_commit_message_with_expressions_is_no_error_and_runs_no_function(bool hasManager, ExpressionMode mode)
    {
        IConfigurationBuilder builder = hasManager ? new ConfigurationManager() : new ConfigurationBuilder();
        builder.Add(new FakeEnvironment((Message, "Write ~{stand}"), ("CI_COMMIT_DESCRIPTION", "~{...} and ~{unknown(x)}"), ("PATH", "x")));

        var root = Build(builder, mode: mode);
        root.VerifyExpressions();
        root.VerifyExpressions();

        _runs.Should().Be(0);
        var entry = _log.Entries.Should().ContainSingle().Which;
        (entry.Level, entry.Id).Should().Be((LogLevel.Debug, 8));
        entry.Text.Should().Contain($"CI_COMMIT_DESCRIPTION, {Message}").And
            .NotContain("PATH").And.NotContain("stand").And.NotContain("unknown");
    }

    [Fact]
    public void A_direct_read_replaces_the_value_and_a_mistake_is_an_error()
    {
        var root = Build(Environment(("MY_DB", "~{stand}"), (Message, "~{none}")));

        root["MY_DB"].Should().Be("abc-50");
        var read = () => root[Message];
        read.Should().Throw<ExpressionException>().Which.Code.Should().Be("no-value");
    }

    [Theory]
    [InlineData("Db:Main")]
    [InlineData("MY_DB:Main")]
    public void A_key_with_a_section_is_checked(string key) =>
        Fail(Build(Environment((key, "~{none}"), ("MY_DB", "~{none}")))).Keys.Should().Equal(key);

    [Theory]
    [InlineData("MY_DB")]
    [InlineData("my_db")]
    [InlineData("ConfigurationExpressions:Presets:stage:MY_DB")]
    public void A_key_that_another_source_has_is_checked(string key)
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new(key, "")]);
        builder.Add(new FakeEnvironment(("MY_DB", "~{none}")));

        Fail(Build(builder)).Keys.Should().Equal("MY_DB");
    }

    [Fact]
    public void A_section_of_another_source_with_the_same_name_is_not_the_same_key()
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new("Contoso:A", "x")]);
        builder.Add(new FakeEnvironment(("CONTOSO", "~{none}")));

        Build(builder).VerifyExpressions();
    }

    [Theory]
    [InlineData("~{config(MY_DB) ?? x}")]
    [InlineData("~{config('my_db') ?? x}")]
    [InlineData("~{echo(a-~{config(MY_DB)}) ?? x}")]
    [InlineData("~{stand ?? ~{config(MY_DB)}}")]
    public void A_key_that_an_expression_refers_to_is_checked(string text)
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new("A", text)]);
        builder.Add(new FakeEnvironment(("MY_DB", "~{unknown}")));

        Fail(Build(builder)).Keys.Should().ContainSingle().Which.Should().BeEquivalentTo("MY_DB");
    }

    [Fact]
    public void A_reference_is_followed_through_other_environment_variables() =>
        Fail(Build(Environment(("Db:Main", "~{config(FIRST) ?? x}"), ("FIRST", "~{stand ?? ~{config(SECOND)}}"), ("SECOND", "~{none}"))))
            .Keys.Should().Equal("SECOND");

    [Fact]
    public void Foreign_keys_that_refer_to_each_other_stay_foreign()
    {
        Build(Environment((Message, "~{config(CI_COMMIT_TITLE)}"), ("CI_COMMIT_TITLE", $"~{{config({Message})}}"))).VerifyExpressions();

        _log.Entries.Should().ContainSingle().Which.Text.Should().Contain($"{Message}, CI_COMMIT_TITLE");
    }

    [Fact]
    public void A_key_that_an_expression_computes_is_not_named_as_unchecked()
    {
        Build(Environment(("Db:Main", "~{config(~{name})}"), ("MY_DB", "~{stand}"))).VerifyExpressions();

        _runs.Should().Be(1);
        _log.Entries.Should().NotContain(entry => entry.Id == 8);
    }

    [Fact]
    public void The_key_that_chooses_the_preset_is_checked() =>
        Fail(Build(Environment(("CONTOSO_STAGE", "~{none}")), o => o.UsePresets("CONTOSO_STAGE"))).Keys.Should().Equal("CONTOSO_STAGE");

    [Theory]
    [InlineData("~{var(Typo)}")]
    [InlineData("~{var(~{stand})}")]
    [InlineData("~{var(Typo")]
    public void A_foreign_text_does_not_hide_an_unused_variable(string text) =>
        Fail(Build(Environment((Message, text), ($"{Vars}:Typo", "x")))).Keys.Should().Equal($"{Vars}:Typo");

    [Fact]
    public void An_environment_that_is_added_after_the_expressions_is_foreign_too()
    {
        var builder = Add(new ConfigurationBuilder());
        builder.Add(new FakeEnvironment((Message, "~{stand}")));
        builder.Build().VerifyExpressions();

        builder.Add(new FakeEnvironment(("Db:Main", "~{stand}")));
        Fail(builder.Build()).Code.Should().Be("later-source");
    }

    [Fact]
    public void Two_environment_sources_do_not_make_a_key_known()
    {
        var builder = Environment((Message, "~{none}"));
        builder.Add(new FakeEnvironment((Message, "~{none}")));

        Build(builder).VerifyExpressions();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_rule_holds_inside_of_a_wrapped_configuration(bool hasOwnExpressions)
    {
        var inner = Environment((Message, "~{none}"), ("Db:Main", "~{none}"), ("MY_DB", "~{none}"));
        if (hasOwnExpressions)
            Add(inner);
        var middle = new ConfigurationBuilder().AddConfiguration(inner.Build()).Build();
        var builder = new ConfigurationBuilder().AddConfiguration(middle);
        builder.AddInMemoryCollection([new("A", "~{config(MY_DB) ?? x}")]);

        // An error of a value that config() reads has the key of that value.
        Fail(Build(builder)).Keys.Should().BeEquivalentTo("Db:Main", "MY_DB");
    }

    [Fact]
    public void A_real_environment_with_a_prefix_is_checked_and_without_one_it_is_not()
    {
        var prefix = $"CONTOSO{Guid.NewGuid():N}_";
        using var variable = new ProcessVariable($"{prefix}DB", "~{none}");

        Build(new ConfigurationBuilder().AddEnvironmentVariables()).VerifyExpressions();
        Fail(Build(new ConfigurationBuilder().AddEnvironmentVariables(prefix))).Keys.Should().Equal("DB");
        Fail(Build(new ConfigurationBuilder().AddEnvironmentVariables(prefix).AddEnvironmentVariables())).Keys.Should().Equal("DB");

        _log.Entries.Should().Contain(entry => entry.Id == 8 && entry.Text.Contains($"{prefix}DB"));
    }

    private static ExpressionException Fail(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        return verify.Should().Throw<ExpressionException>().Which;
    }

    private static IConfigurationBuilder Environment(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().Add(new FakeEnvironment(values));

    private IConfigurationRoot Build(
        IConfigurationBuilder builder,
        Action<ExpressionOptions>? configure = null,
        ExpressionMode mode = ExpressionMode.Expand) => Add(builder, configure, mode).Build();

    private IConfigurationBuilder Add(
        IConfigurationBuilder builder,
        Action<ExpressionOptions>? configure = null,
        ExpressionMode mode = ExpressionMode.Expand) => builder.AddExpressions(mode, o =>
        {
            o.LoggerFactory = _log.CreateFactory();
            o.AddFunc("stand", _ =>
            {
                _runs++;
                return "abc-50";
            });
            o.AddFunc("none", _ => null).AddFunc("name", _ => "MY_DB").AddFunc("echo", (_, text) => text);
            configure?.Invoke(o);
        });

    /// <summary>The provider of .NET with fixed values, so that a parallel test does not see them.</summary>
    private sealed class FakeEnvironment(params (string Key, string Value)[] values)
        : EnvironmentVariablesConfigurationProvider, IConfigurationSource
    {
        public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

        public override void Load()
        {
            foreach (var (key, value) in values)
                Data[key] = value;
        }
    }
}
