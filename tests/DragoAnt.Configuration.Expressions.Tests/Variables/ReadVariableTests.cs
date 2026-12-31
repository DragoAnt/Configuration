using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Variables;

/// <summary>A function reads a variable with the rules of ~{var(...)}.</summary>
public sealed class ReadVariableTests
{
    private const string Vars = "ConfigurationExpressions:Vars";
    private const string Secret = "hunter2";

    private readonly RecordingLoggerProvider _log = new();

    [Fact]
    public void It_gives_the_value_with_its_expressions_the_default_or_null()
    {
        var root = Build(
            o => o.AddVar("Port", "the port", "~{stand}-1"),
            ($"{Vars}:Db:Host", "~{stand}.contoso.example"),
            ("Host", "~{read(DB:host)}"),
            ("Port", "~{read(Port)}"),
            ("Missing", "~{read(Missing) ?? none}"));

        root["Host"].Should().Be("abc-50.contoso.example");
        root["Port"].Should().Be("abc-50-1");
        root["Missing"].Should().Be("none");
    }

    [Fact]
    public void It_reads_the_section_and_the_preset_of_the_application()
    {
        var root = Build(
            o => o.UsePresets().SectionName = "Contoso",
            ("Contoso:Vars:Host", "db1"),
            ("Contoso:Preset", "stage"),
            ("Contoso:Presets:stage:Contoso:Vars:Host", "db2"),
            ("Db", "~{read(Host)}"));

        root["Db"].Should().Be("db2");
        root.VerifyExpressions();
    }

    [Fact]
    public void An_extension_has_it_too() =>
        Build(
            o => o.AddExtension<GitExtension>(git => git.AddFunc("stand2", ctx => ctx.ReadVariable("Host"))),
            ($"{Vars}:Host", "db1"),
            ("Db", "~{stand2}"))["Db"].Should().Be("db1");

    [Fact]
    public void It_works_on_another_thread_too()
    {
        var root = Build(
            o => o.AddFunc("own", ctx => Task.Factory.StartNew(
                () => ctx.ReadVariable("Host"),
                TestContext.Current.CancellationToken,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).Result),
            ($"{Vars}:Host", "~{stand}"),
            ("Db", "~{own}"));

        root["Db"].Should().Be("abc-50");
    }

    [Fact]
    public void The_variable_counts_as_used_and_another_one_does_not()
    {
        var error = Fail(Build(_ => { }, ($"{Vars}:Host", "db1"), ($"{Vars}:Hots", "db2"), ("Db", "~{read(Host)}")));

        error.Keys.Should().Equal($"{Vars}:Hots");
        error.Code.Should().Be("unused-variable");
    }

    [Fact]
    public void A_plain_value_over_the_function_needs_a_declared_variable()
    {
        (string, string)[] values = [($"{Vars}:Host", "db1"), ("Db", "~{read(Host)}")];

        var error = Fail(Override(_ => { }));

        error.Code.Should().Be("unused-variable");
        error.Message.Should().Contain("Declare every variable that code reads with o.AddVar");
        Override(o => o.AddVar("Host", "the server")).VerifyExpressions();

        IConfigurationRoot Override(Action<ExpressionOptions> configure) =>
            Add(configure, values).AddInMemoryCollection([new("Db", "test")]).Build();
    }

    [Fact]
    public void A_kept_result_counts_for_each_configuration_that_uses_it()
    {
        var manager = new ConfigurationManager();
        manager.AddInMemoryCollection([new($"{Vars}:Host", "db1"), new("Db", "~{read(Host)}")]);
        manager.AddExpressions(ExpressionMode.Expand, Configure);
        manager["Db"].Should().Be("db1");

        manager.AddInMemoryCollection([new("Later", "x")]);
        manager.AddExpressions(_ => { });

        manager.VerifyExpressions();
    }

    [Fact]
    public void A_computed_name_switches_the_check_of_the_other_variables_off()
    {
        var root = Build(_ => { }, ($"{Vars}:abc-50", "db1"), ($"{Vars}:Other", "x"), ("Db", "~{read(~{stand})}"));

        root.VerifyExpressions();

        root["Db"].Should().Be("db1");
        _log.Entries.Should().ContainSingle(entry => entry.Id == 7).Which.Text.Should().StartWith("Db: ");
    }

    [Theory]
    [InlineData("~{read(Host)}", "~{read(Host)}")]
    [InlineData("~{var(Host)}", "~{read(Host)}")]
    [InlineData("~{config(Db)}", "~{read(Host) ?? x}")]
    public void A_cycle_is_an_error_and_not_an_endless_loop(string variable, string text)
    {
        var root = Build(_ => { }, ($"{Vars}:Host", variable), ("Db", text));

        Fail(root).Code.Should().BeOneOf("cycle", "reads-itself");
    }

    [Fact]
    public void A_mistake_in_the_variable_has_its_own_key() =>
        Fail(Build(_ => { }, ($"{Vars}:Host", "~{none}"), ("Db", "~{read(Host) ?? x}"))).Keys.Should().Equal($"{Vars}:Host");

    [Fact]
    public void A_name_that_an_expression_computed_is_not_shown()
    {
        var root = Build(_ => { }, ($"{Vars}:{Secret}", "~{none}"), ("Db", "~{read(~{secret})}"));

        var read = () => root["Db"];
        var error = read.Should().Throw<ExpressionException>().Which;

        error.Code.Should().Be("computed-key");
        error.ToString().Should().NotContain(Secret);
        _log.Entries.Should().NotContain(entry => entry.Text.Contains(Secret));
    }

    [Fact]
    public void A_value_of_a_later_source_is_an_error()
    {
        var builder = Add(_ => { }, ($"{Vars}:Host", "db1"), ("Db", "~{read(Host)}"));
        builder.AddInMemoryCollection([new($"{Vars}:Host", "db2")]);

        Fail(builder.Build()).Code.Should().Be("later-override");
    }

    [Theory]
    [InlineData("~{stand}", false)]
    [InlineData("db1", true)]
    public void A_public_function_shows_a_plain_variable_only(string variable, bool isShown)
    {
        var root = Build(
            o => o.AddExtension<GitExtension>(git => git.AddFunc("open", ctx => ctx.ReadVariable("Host"))),
            ($"{Vars}:Host", variable),
            ("Db", "~{open}"));

        _ = root["Db"];

        _log.Entries.Single(entry => entry.Text.StartsWith("Db: ", StringComparison.Ordinal)).Text.Contains(" = ").Should().Be(isShown);
    }

    [Fact]
    public void Where_expressions_are_not_replaced_no_function_runs()
    {
        var root = new ConfigurationBuilder()
            .AddInMemoryCollection([new($"{Vars}:Host", "db1"), new("Db", "~{read(Host)}")])
            .AddExpressions(ExpressionMode.Reject, Configure).Build();

        Fail(root).Code.Should().Be("not-local");
    }

    [Theory]
    [InlineData("")]
    [InlineData(":a")]
    [InlineData("a::b")]
    public void A_name_that_no_variable_can_have_is_an_error(string name)
    {
        Exception? error = null;
        var root = Build(
            o => o.AddFunc("wrong", ctx =>
            {
                error = ctx.Invoking(it => it.ReadVariable(name)).Should().Throw<ArgumentException>().Which;
                ctx.Invoking(it => it.ReadVariable(null!)).Should().Throw<ArgumentNullException>();
                return "";
            }),
            ("Db", "~{wrong}"));

        root["Db"].Should().BeEmpty();

        error!.Message.Should().EndWith("#bad-name");
    }

    private static ExpressionException Fail(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        return verify.Should().Throw<ExpressionException>().Which;
    }

    private IConfigurationRoot Build(Action<ExpressionOptions> configure, params (string Key, string Value)[] values) =>
        Add(configure, values).Build();

    private IConfigurationBuilder Add(Action<ExpressionOptions> configure, params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                Configure(o);
                configure(o);
            });

    private void Configure(ExpressionOptions options)
    {
        options.LoggerFactory = _log.CreateFactory();
        options.AddFunc("read", (ctx, name) => ctx.ReadVariable(name)).AddFunc("stand", _ => "abc-50")
            .AddFunc("none", _ => null).AddFunc("secret", _ => Secret);
    }
}
