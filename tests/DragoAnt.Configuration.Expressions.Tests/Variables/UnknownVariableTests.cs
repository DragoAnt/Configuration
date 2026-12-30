using System.Text;
using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Variables;

/// <summary>The check of the names in the section of the package.</summary>
public sealed class UnknownVariableTests : IDisposable
{
    private const string Vars = "ConfigurationExpressions:Vars";
    private const string Secret = "hunter2";

    private readonly TempFolder _temp = new();
    private readonly RecordingLoggerProvider _log = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_typo_in_a_file_is_one_line_with_the_near_name_the_known_names_and_the_file(bool hasManager)
    {
        IConfigurationBuilder builder = hasManager ? new ConfigurationManager() : new ConfigurationBuilder();
        builder.AddInMemoryCollection([
            new("A", "~{var(local-postgres-server)}"), new("B", "~{var(local-mssql-server)}"),
            new($"{Vars}:local-postgres-server", "db1"), new($"{Vars}:local-mssql-server", "db2")]);
        var file = Path.Combine(_temp.Path, "secrets.json");
        File.WriteAllText(file, $$"""{"{{Vars}}:local-postgre-server":"{{Secret}}"}""");
        builder.AddJsonFile(file);

        var error = Fail(Build(builder));

        error.Keys.Should().Equal($"{Vars}:local-postgre-server");
        error.Code.Should().Be("unused-variable");
        error.Message.Should().Be(
            $"{Vars}:local-postgre-server: no expression uses this variable. Did you mean local-postgres-server? "
            + "Known: local-mssql-server, local-postgres-server. Source: JsonConfigurationProvider for 'secrets.json' (Required). "
            + "Fix: correct the name or remove the line. Declare every variable that code reads with o.AddVar, because this check sees such "
            + "a read only when the function runs. When the settings of another environment use it, declare it too "
            + "or set o.AllowUnusedVars = true. Docs: https://dragoant.github.io/Configuration/errors/#unused-variable");
    }

    [Fact]
    public void A_name_that_is_not_near_gets_no_suggestion()
    {
        Fail(Build(($"{Vars}:Queue", "x"), ($"{Vars}:Domain", "x"), ("A", "~{var(Domain)}")))
            .Message.Should().Contain("Known: Domain.").And.NotContain("Did you mean");
        Fail(Build(($"{Vars}:Queue", "x"))).Message.Should().Contain("Known: none.");
    }

    [Fact]
    public void Every_source_with_the_typo_has_its_own_line()
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new($"{Vars}:Typo", "x")]);
        builder.AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes($$"""{"{{Vars}}:typo":"x"}""")));

        var error = Fail(Build(builder));

        error.Keys.Should().ContainSingle();
        error.Message.Split(Environment.NewLine).Should().HaveCount(2);
    }

    [Theory]
    [InlineData("~{var(X)}")]
    [InlineData("~{ var( x ) }")]
    [InlineData("~{var('X')}")]
    [InlineData("~{config(ConfigurationExpressions:Vars:X)}")]
    [InlineData("~{stand ?? ~{var(X)}}")]
    [InlineData("~{var(Missing) ?? ~{var(X)}}")]
    [InlineData("~{var(X) ?? ~{stand}}")]
    [InlineData("~{echo(a-~{var(X)})}")]
    [InlineData("~{prefix($)}${var(X)}")]
    public void A_variable_that_an_expression_uses_is_known(string text) => Build(($"{Vars}:X", "x"), ("A", text)).VerifyExpressions();

    [Theory]
    [InlineData("ConfigurationExpressions:Presets:stage:A", "~{var(X)}")]
    [InlineData("ConfigurationExpressions:Presets:stage:ConfigurationExpressions:Vars:Y", "~{var(X)}~{var(Y)}")]
    public void A_preset_that_is_not_chosen_counts(string key, string text) =>
        BuildWithPresets(($"{Vars}:X", "x"), (key, text)).VerifyExpressions();

    [Fact]
    public void A_value_that_a_later_source_replaces_counts()
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new($"{Vars}:X", "x"), new("A", "~{var(X)}")]);
        builder.AddInMemoryCollection([new("A", "plain")]);

        Build(builder).VerifyExpressions();
    }

    [Theory]
    [InlineData("Srver", "Server", "Did you mean Server?")]
    [InlineData("Other", "Server", "Known: Server.")]
    public void A_typo_inside_of_a_preset_is_found_also_when_it_is_not_chosen(string name, string used, string shown)
    {
        const string preset = "ConfigurationExpressions:Presets:stage:";

        var error = Fail(BuildWithPresets(("A", $"~{{var({used})}}"), ($"{Vars}:Server", "x"), ($"{preset}{Vars}:{name}", Secret)));

        error.Keys.Should().Equal($"{preset}{Vars}:{name}");
        error.Message.Should().Contain("no expression uses this variable").And.Contain(shown).And.NotContain(Secret);
    }

    [Theory]
    [InlineData("ConfigurationExpressions:Var:Server", "ConfigurationExpressions:Var", "Did you mean Vars?")]
    [InlineData("ConfigurationExpressions:Preset s:stage:A", "ConfigurationExpressions:Preset s", "Did you mean Presets?")]
    [InlineData("ConfigurationExpressions:GitBrnch", "ConfigurationExpressions:GitBrnch", "Did you mean GitBranch?")]
    [InlineData("ConfigurationExpressions:Timeout", "ConfigurationExpressions:Timeout", "Known: GitBranch, Preset, Presets, Vars.")]
    [InlineData(
        "ConfigurationExpressions:Presets:stage:ConfigurationExpressions:Var:A",
        "ConfigurationExpressions:Presets:stage:ConfigurationExpressions:Var",
        "Did you mean Vars?")]
    public void An_unknown_key_in_the_section_is_an_error_in_every_mode(string key, string shownKey, string shown)
    {
        foreach (var mode in new[] { ExpressionMode.Expand, ExpressionMode.Reject })
        {
            var builder = new ConfigurationBuilder().AddInMemoryCollection([new(key, Secret)]);
            var error = Fail(Build(builder, o => o.UsePresets().AllowUnusedVars = true, mode));

            error.Code.Should().Be("unknown-setting");
            error.Keys.Should().Equal(shownKey);
            error.Message.Should().Contain("the package has no setting with this name").And.Contain(shown).And
                .Contain("Fix: correct the name or remove the line.").And.NotContain(Secret);
        }
    }

    [Fact]
    public void The_known_keys_of_the_section_are_no_error() => BuildWithPresets(
        ("ConfigurationExpressions:GitBranch", "main"),
        ("configurationexpressions:preset", "stage"),
        ("ConfigurationExpressions:Presets:stage:A", "x"),
        ("ConfigurationExpressions:Presets:stage:ConfigurationExpressions:GitBranch", "x")).VerifyExpressions();

    [Theory]
    [InlineData("ConfigurationExpressions:Stage")]
    [InlineData("ConfigurationExpressions:Vars:Stage")]
    public void The_own_key_that_chooses_the_preset_is_known(string key) => Build(
        new ConfigurationBuilder().AddInMemoryCollection([new(key, "a"), new("ConfigurationExpressions:Presets:a:K", "x")]),
        o => o.UsePresets(key)).VerifyExpressions();

    [Fact]
    public void Another_section_name_moves_the_check()
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([
            new("Contoso:Expressions:Vars:Typo", "x"), new("ConfigurationExpressions:Vars:Typo", "x")]);

        Fail(Build(builder, o => o.SectionName = "Contoso:Expressions")).Keys.Should().Equal("Contoso:Expressions:Vars:Typo");
    }

    [Theory]
    [InlineData("~{var(~{stand})}")]
    [InlineData("~{var(db-~{stand}) ?? x}")]
    [InlineData("~{config(~{stand}) ?? x}")]
    [InlineData("~{config(ConfigurationExpressions:~{stand}) ?? x}")]
    public void A_computed_name_switches_the_check_off_and_the_log_says_so_once(string text)
    {
        var root = Build(($"{Vars}:abc-50", "x"), ($"{Vars}:Typo", "x"), ("A", text), ("B", text));

        root.VerifyExpressions();
        root.VerifyExpressions();

        _log.Entries.Should().ContainSingle(entry => entry.Id == 7).Which.Text.Should()
            .StartWith("A: an expression computes the name of a variable").And.Contain("AddVar");
    }

    [Fact]
    public void A_computed_name_keeps_the_check_of_the_section() =>
        Fail(Build(($"{Vars}:abc-50", "x"), ("A", "~{var(~{stand})}"), ("ConfigurationExpressions:Var:A", "x")))
            .Keys.Should().Equal("ConfigurationExpressions:Var");

    [Fact]
    public void A_computed_key_that_cannot_be_a_variable_keeps_the_check()
    {
        var root = Build(($"{Vars}:Typo", "x"), ("Shop:abc-50", "x"), ("A", "~{config(Shop:~{stand})}"));

        Fail(root).Keys.Should().Equal($"{Vars}:Typo");
        _log.Entries.Should().NotContain(entry => entry.Id == 7);
    }

    [Fact]
    public void The_switch_allows_unused_variables_and_writes_nothing()
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new($"{Vars}:Other", "x"), new("A", "~{var(~{stand}) ?? x}")]);

        Build(builder, o => o.AllowUnusedVars = true).VerifyExpressions();

        _log.Entries.Should().NotContain(entry => entry.Id == 7);
    }

    [Fact]
    public void The_switch_is_off_by_default_and_a_failed_call_does_not_change_it()
    {
        new ExpressionOptions().AllowUnusedVars.Should().BeFalse();
        var builder = Add(new ConfigurationManager());

        var add = () => builder.AddExpressions(ExpressionMode.Expand, o =>
        {
            o.AllowUnusedVars = true;
            throw new TimeoutException();
        });

        add.Should().Throw<TimeoutException>();
        builder.Sources.OfType<ExpressionConfigurationSource>().First().Options.AllowUnusedVars.Should().BeFalse();
    }

    [Fact]
    public void A_mode_that_replaces_nothing_does_not_look_for_unused_variables() =>
        Build(new ConfigurationBuilder().AddInMemoryCollection([new($"{Vars}:Typo", "x")]), mode: ExpressionMode.Reject).VerifyExpressions();

    [Fact]
    public void A_name_in_quotes_is_used_but_not_shown()
    {
        var root = Build(("A", $"~{{var('{Secret}')}}"), ($"{Vars}:{Secret}", "x"), ($"{Vars}:hunter3", "x"));

        Fail(root).Message.Should().Contain("Known: none.").And.NotContain(Secret);
    }

    [Fact]
    public void A_wrong_expression_does_not_make_its_variable_unused() =>
        Fail(Build(($"{Vars}:Server", "x"), ("A", "~{var(Server"))).Keys.Should().Equal("A");

    [Fact]
    public void All_mistakes_are_in_one_error()
    {
        var error = Fail(Build(($"{Vars}:Srver", "x"), ("A", "~{var(Server)}"), ("ConfigurationExpressions:Var", "x")));

        error.Mistakes.Select(mistake => (mistake.Code, mistake.Key)).Should().BeEquivalentTo([
            ("unused-variable", $"{Vars}:Srver"), ("unknown-setting", "ConfigurationExpressions:Var"), ("key-not-set", (string?)"A")]);
    }

    [Fact]
    public void The_sources_of_an_inner_configuration_count_and_have_their_own_name()
    {
        var file = Path.Combine(_temp.Path, "inner.json");
        File.WriteAllText(file, $$"""{"{{Vars}}:Typo":"x","{{Vars}}:X":"x","A":"~{var(X)}"}""");
        var inner = new ConfigurationBuilder().AddJsonFile(file).Build();

        var error = Fail(Build(new ConfigurationBuilder().AddConfiguration(inner)));

        error.Keys.Should().Equal($"{Vars}:Typo");
        error.Message.Should().Contain("inner.json");
    }

    [Fact]
    public void An_inner_configuration_with_its_own_expressions_is_left_to_its_own_check()
    {
        var inner = Build(($"{Vars}:X", "x"), ("A", "~{var(X)}"));

        Build(new ConfigurationBuilder().AddConfiguration(inner)).VerifyExpressions();
    }

    private static ExpressionException Fail(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        var error = verify.Should().Throw<ExpressionException>().Which;
        error.ToString().Should().NotContain(Secret + "\"");
        return error;
    }

    private IConfigurationRoot Build(params (string Key, string Value)[] values) => Build(Sources(values));

    private IConfigurationRoot BuildWithPresets(params (string Key, string Value)[] values) => Build(Sources(values), o => o.UsePresets());

    private static IConfigurationBuilder Sources((string Key, string Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)));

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
            o.AddFunc("stand", _ => "abc-50").AddFunc("echo", (_, text) => text);
            configure?.Invoke(o);
        });
}
