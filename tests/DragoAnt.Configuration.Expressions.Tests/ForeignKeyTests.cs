using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Environment variables that the application does not know are plain text and must not stop it.</summary>
public sealed class ForeignKeyTests
{
    private const string Vars = "ConfigurationExpressions:Vars";
    private const string Message = "CI_COMMIT_MESSAGE";

    private readonly RecordingLoggerProvider _log = new();
    private int _runs;

    public static TheoryData<bool, ExpressionMode> Builders => new()
    {
        { true, ExpressionMode.Expand },
        { true, ExpressionMode.Reject },
        { false, ExpressionMode.Expand },
        { false, ExpressionMode.Reject },
    };

    [Theory]
    [MemberData(nameof(Builders))]
    public void A_commit_message_with_expressions_is_plain_text_on_every_read(bool hasManager, ExpressionMode mode)
    {
        IConfigurationBuilder builder = hasManager ? new ConfigurationManager() : new ConfigurationBuilder();
        builder.Add(new FakeEnvironment(
            (Message, "Write ~{stand}"),
            ("CI_COMMIT_DESCRIPTION", "~{...} and ~{unknown(x)}"),
            ("CI_COMMIT_TITLE", "~{none} ~{{x}"),
            ("PATH", "x")));

        var root = Build(builder, mode: mode);
        root.VerifyExpressions();
        root.VerifyExpressions();

        root[Message].Should().Be("Write ~{stand}");
        root["CI_COMMIT_DESCRIPTION"].Should().Be("~{...} and ~{unknown(x)}");
        root.AsEnumerable().Should().Contain(new KeyValuePair<string, string?>("CI_COMMIT_TITLE", "~{none} ~{{x}"));
        root.GetDebugView().Should().Contain($"{Message}=Write ~{{stand}} (").And.Contain("CI_COMMIT_TITLE=~{none} ~{{x} (");
        _runs.Should().Be(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_entry_for_each_variable_says_that_it_was_not_replaced_and_how_to_change_that(bool isChecked)
    {
        var root = Build(Environment(
            (Message, "Write ~{stand}"),
            ("CI_COMMIT_TITLE", "~{unknown(~{config(x)})}"),
            ("NOT_KNOWN", "~{unknown(x)}"),
            ("NOT_PARSED", "~{...} ~{stand}"),
            ("ESCAPED", "~{{stand}")));

        for (var index = 0; index < 2; index++)
        {
            if (isChecked)
                root.VerifyExpressions();
            else
                _ = root.GetDebugView();
        }

        _log.Entries.Should().HaveCount(2).And.AllSatisfy(entry =>
        {
            (entry.Level, entry.Id).Should().Be((LogLevel.Information, 8));
            entry.Text.Should().Contain("was not replaced").And.Contain("appsettings.json").And.Contain("config()").And.Contain("Db__Main").And
                .Contain("prefix").And.NotContain("stand").And.NotContain("unknown");
        });
        _log.Entries.Select(entry => entry.Text.Split(':')[0]).Should().BeEquivalentTo("CI_COMMIT_TITLE", Message);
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
    public void A_key_that_another_source_has_is_replaced_and_checked(string key)
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new(key, "")]);
        builder.Add(new FakeEnvironment(("MY_DB", "~{stand}")));
        var root = Build(builder, o => o.UsePresets());

        root["MY_DB"].Should().Be("abc-50");

        root["MY_DB"] = "~{none}";
        Fail(root).Keys.Should().Equal("MY_DB");
    }

    [Fact]
    public void A_section_of_another_source_with_the_same_name_is_not_the_same_key()
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new("Contoso:A", "x")]);
        builder.Add(new FakeEnvironment(("CONTOSO", "~{none}")));
        var root = Build(builder);

        root.VerifyExpressions();
        root["Contoso"].Should().Be("~{none}");
    }

    [Theory]
    [InlineData("~{config(MY_DB) ?? x}")]
    [InlineData("~{config('my_db') ?? x}")]
    [InlineData("~{echo(a-~{config(MY_DB)}) ?? x}")]
    [InlineData("~{stand ?? ~{config(MY_DB)}}")]
    public void A_key_that_an_expression_refers_to_is_replaced_and_checked(string text)
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new("A", text)]);
        builder.Add(new FakeEnvironment(("MY_DB", "~{unknown}")));
        var root = Build(builder);

        Fail(root).Keys.Should().ContainSingle().Which.Should().BeEquivalentTo("MY_DB");

        root["MY_DB"] = "~{stand}";
        root["MY_DB"].Should().Be("abc-50");
    }

    [Fact]
    public void A_reference_is_followed_through_other_environment_variables() =>
        Fail(Build(Environment(("Db:Main", "~{config(FIRST) ?? x}"), ("FIRST", "~{stand ?? ~{config(SECOND)}}"), ("SECOND", "~{none}"))))
            .Keys.Should().Equal("SECOND");

    [Fact]
    public void Foreign_keys_that_refer_to_each_other_stay_foreign()
    {
        var root = Build(Environment((Message, "~{config(CI_COMMIT_TITLE)}"), ("CI_COMMIT_TITLE", $"~{{config({Message})}}")));

        root.VerifyExpressions();

        root[Message].Should().Be("~{config(CI_COMMIT_TITLE)}");
        _log.Entries.Should().HaveCount(2).And.OnlyContain(entry => entry.Id == 8);
    }

    [Fact]
    public void A_key_that_an_expression_computes_is_replaced_for_that_expression()
    {
        var root = Build(Environment(("Db:Main", "~{config(~{name})}"), ("MY_DB", "~{stand}")));

        root.VerifyExpressions();

        root["Db:Main"].Should().Be("abc-50");
        _runs.Should().Be(1);
        _log.Entries.Should().NotContain(entry => entry.Id == 8);
        root["MY_DB"].Should().Be("~{stand}", "no other source names it");
    }

    [Fact]
    public void The_key_that_chooses_the_preset_is_replaced_and_checked()
    {
        Build(Environment(("CONTOSO_STAGE", "~{echo(a)}"), ("ConfigurationExpressions:Presets:a:Db", "x")), Use)["CONTOSO_STAGE"]
            .Should().Be("a");
        Fail(Build(Environment(("CONTOSO_STAGE", "~{none}")), Use)).Keys.Should().Equal("CONTOSO_STAGE");

        static void Use(ExpressionOptions options) => options.UsePresets("CONTOSO_STAGE");
    }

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
        var root = Build(builder);

        root.VerifyExpressions();
        root[Message].Should().Be("~{none}");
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
        var root = Build(builder);

        // An error of a value that config() reads has the key of that value.
        Fail(root).Keys.Should().BeEquivalentTo("Db:Main", "MY_DB");
        root[Message].Should().Be("~{none}");
    }

    [Fact]
    public void A_source_that_is_added_later_or_changes_makes_the_key_known()
    {
        var manager = new ConfigurationManager();
        manager.Sources.Add(new FakeEnvironment(("MY_DB", "~{stand}")));
        Add(manager);
        manager["MY_DB"].Should().Be("~{stand}");

        manager.AddInMemoryCollection([new("A", "x")]);
        manager["MY_DB"].Should().Be("~{stand}");

        manager["A"] = "~{config(MY_DB)}";
        manager["MY_DB"].Should().Be("abc-50");
    }

    [Fact]
    public void A_second_call_that_names_the_key_makes_it_known()
    {
        var manager = new ConfigurationManager();
        manager.Sources.Add(new FakeEnvironment(("CONTOSO_STAGE", "~{echo(a)}")));
        Add(manager);
        manager["CONTOSO_STAGE"].Should().Be("~{echo(a)}");

        manager.AddInMemoryCollection([new("ConfigurationExpressions:Presets:a:Db", "x")]);
        manager.AddExpressions(ExpressionMode.Expand, o => o.UsePresets("CONTOSO_STAGE"));

        manager["CONTOSO_STAGE"].Should().Be("a");
        manager["Db"].Should().Be("x");
    }

    [Fact]
    public void A_real_environment_with_a_prefix_is_checked_and_without_one_it_is_not()
    {
        var prefix = $"CONTOSO{Guid.NewGuid():N}_";
        using var variable = new ProcessVariable($"{prefix}DB", "~{none}");
        var whole = Build(new ConfigurationBuilder().AddEnvironmentVariables());

        whole.VerifyExpressions();
        whole[$"{prefix}DB"].Should().Be("~{none}");
        Fail(Build(new ConfigurationBuilder().AddEnvironmentVariables(prefix))).Keys.Should().Equal("DB");
        Fail(Build(new ConfigurationBuilder().AddEnvironmentVariables(prefix).AddEnvironmentVariables())).Keys.Should().Equal("DB");

        _log.Entries.Should().Contain(entry => entry.Id == 8 && entry.Text.Contains($"{prefix}DB"));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(" Prefix: ''", false)]
    [InlineData(" Prefix: 'APP_'", true)]
    public void The_text_of_the_provider_tells_if_it_has_a_prefix(string end, bool isChecked)
    {
        var builder = new ConfigurationBuilder();
        builder.Add(new FakeEnvironment((Message, "~{none}")) { Text = $"EnvironmentVariablesConfigurationProvider{end}" });
        var root = Build(builder);

        if (isChecked)
            Fail(root).Keys.Should().Equal(Message);
        else
            root.VerifyExpressions();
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
}
