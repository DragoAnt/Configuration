using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class VariableTests
{
    private readonly EvaluatorHost _host = new();
    private int _runs;

    public static TheoryData<IConfigurationBuilder> Builders => [new ConfigurationBuilder(), new ConfigurationManager()];

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void A_value_is_written_once_and_used_in_many_keys(IConfigurationBuilder builder)
    {
        var root = Add(
            builder,
            ("ConfigurationExpressions:Vars:Domain", "contoso.example"),
            ("ConfigurationExpressions:Vars:Db:Host", "db1"),
            ("Api", "https://api.~{var(Domain)}"),
            ("Shop", "https://shop.~{var(domain)}/~{var(Db:Host)}"),
            ("Mail", "robin@~{ var( Domain ) }")).Build();

        root["Api"].Should().Be("https://api.contoso.example");
        root["Shop"].Should().Be("https://shop.contoso.example/db1");
        root["Mail"].Should().Be("robin@contoso.example");
    }

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void The_function_of_a_variable_runs_once_for_all_its_users(IConfigurationBuilder builder)
    {
        var root = Add(
            builder,
            ("ConfigurationExpressions:Vars:Pwd", "~{keyring(contoso)}"),
            ("Orders", "Password=~{var(Pwd) | conn}"),
            ("Retail", "Database=retail;Password=~{var(Pwd) | conn}")).Build();

        root["Orders"].Should().Be("Password=\"contoso;1\"");
        root["Retail"].Should().Be("Database=retail;Password=\"contoso;1\"");
        _runs.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void A_later_source_changes_a_variable_for_all_its_users(IConfigurationBuilder builder)
    {
        builder.AddInMemoryCollection(
        [
            new("ConfigurationExpressions:Vars:Server", "db1"),
            new("ConfigurationExpressions:Vars:Address", "~{var(Server)}:5432"),
            new("Orders", "Server=~{var(Server)}"),
            new("Retail", "Server=~{var(Address)}"),
        ]);

        var root = Add(builder, ("ConfigurationExpressions:Vars:Server", "localhost")).Build();

        root["Orders"].Should().Be("Server=localhost");
        root["Retail"].Should().Be("Server=localhost:5432");
    }

    [Fact]
    public void A_missing_variable_is_an_error_that_names_the_key_to_add()
    {
        var error = _host.Fail("https://~{var(Domain)}");

        error.Keys.Should().Equal("Main");
        error.Message.Should().StartWith("Main: ~{var(Domain)} has no value").And.Contain("ConfigurationExpressions:Vars:Domain").And
            .Contain("Fix: add ConfigurationExpressions:Vars:Domain").And.Contain("test.json").And.EndWith("#key-not-set");
    }

    [Fact]
    public void The_fallback_replaces_a_missing_variable() =>
        _host.Evaluate("~{var(Domain) ?? localhost}").Should().Be("localhost");

    [Fact]
    public void The_error_of_a_missing_variable_does_not_show_a_quoted_or_computed_name()
    {
        _host.Options.AddFunc("secret", _ => "hunter2");

        _host.Fail("~{var('hunter2')}").Message.Should().StartWith("Main: ~{var(***)} has no value").And.NotContain("hunter2");
        _host.Fail("~{var(~{secret})}").Message.Should().StartWith("Main: ~{var(~{secret})} has no value").And.NotContain("hunter2");
    }

    [Theory]
    [InlineData("~{var('')}", "~{var(***)}")]
    [InlineData("~{var('') ?? x}", "~{var(***) ?? ***}")]
    [InlineData("~{var(~{empty}) ?? x}", "~{var(~{empty}) ?? ***}")]
    [InlineData("~{keyring(a) ?? ~{var('')}}", "~{var(***)}")]
    public void An_empty_name_is_an_error_that_no_fallback_hides(string text, string shown)
    {
        AddFunctions(_host.Options);
        _host.Values["ConfigurationExpressions:Vars:"] = "x";

        _host.Fail(text).Message.Should().StartWith($"Main: {shown} has an empty name").And
            .Contain("Fix: ").And.EndWith("#empty-variable-name");
        _runs.Should().Be(0);
    }

    [Fact]
    public void A_cycle_of_variables_is_an_error_with_the_path()
    {
        _host.Values["ConfigurationExpressions:Vars:A"] = "~{var(B)}";
        _host.Values["ConfigurationExpressions:Vars:B"] = "~{config(ConfigurationExpressions:Vars:A) ?? x}";

        _host.Fail("~{var(A)}").Message.Should().Contain(
            "cycle: ConfigurationExpressions:Vars:A -> ConfigurationExpressions:Vars:B -> ConfigurationExpressions:Vars:A.").And.EndWith("#cycle");
    }

    [Fact]
    public void A_function_that_reads_its_own_variable_is_an_error()
    {
        _host.Options.AddFunc("own", _ => _host.EvaluateKey("ConfigurationExpressions:Vars:A"));
        _host.Values["ConfigurationExpressions:Vars:A"] = "~{own}";

        _host.Fail("~{var(A)}").Message.Should().StartWith("ConfigurationExpressions:Vars:A: ~{own} reads itself");
    }

    [Fact]
    public void An_error_behind_a_computed_name_does_not_show_that_name()
    {
        AddFunctions(_host.Options);
        _host.Options.AddFunc("secret", _ => "hunter2");
        _host.Values["ConfigurationExpressions:Vars:hunter2"] = "~{none}";

        var error = _host.Fail("~{var(~{secret})}");

        error.Keys.Should().Equal("Main");
        error.Message.Should().StartWith("Main: ~{var(~{secret})} ").And.EndWith("#computed-key").And.NotContain("hunter2");
    }

    [Fact]
    public void The_check_shows_the_mistake_of_a_variable_once()
    {
        var root = Add(
            new ConfigurationBuilder(),
            ("ConfigurationExpressions:Vars:Pwd", "~{none}"),
            ("Orders", "~{var(Pwd)}"),
            ("Retail", "~{var(Pwd)}"),
            ("Shop", "~{var(Missing)}")).Build();

        var error = FailCheck(root);

        error.Keys.Should().Equal("ConfigurationExpressions:Vars:Pwd", "Shop");
        error.Message.Should().Contain("ConfigurationExpressions:Vars:Pwd: ~{none} has no value").And.Contain("Shop: ~{var(Missing)} has no value");
    }

    [Fact]
    public void The_check_shows_a_variable_that_a_source_after_the_expressions_changes()
    {
        var builder = Add(new ConfigurationBuilder(), ("ConfigurationExpressions:Vars:Server", "db1"), ("Orders", "~{var(Server)}"));
        builder.AddInMemoryCollection([new("ConfigurationExpressions:Vars:Server", "localhost")]);

        var error = FailCheck(builder.Build());

        error.Keys.Should().Equal("ConfigurationExpressions:Vars:Server");
        error.Message.Should().StartWith("ConfigurationExpressions:Vars:Server: ").And.Contain("var()").And.EndWith("#later-override");
    }

    [Fact]
    public void Verify_shows_the_expression_as_it_is_written()
    {
        _host.Settings = new(ExpressionMode.Reject, "Production");

        _host.Fail("~{var(Domain)}").Message.Should().StartWith("Main: ~{var(Domain)} is not allowed");
    }

    [Fact]
    public void The_log_shows_the_expression_as_it_is_written_and_no_result()
    {
        using var logs = new RecordingLoggerProvider();
        using var factory = logs.CreateFactory();
        _host.Options.LoggerFactory = factory;
        _host.Values["ConfigurationExpressions:Vars:Pwd"] = "hunter2";

        _host.Evaluate("~{var(Pwd)}");

        logs.Entries.Select(entry => entry.Text).Should().Equal("Main: replaced ~{var(Pwd)}. Source: test.json");
    }

    private static ExpressionException FailCheck(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        return verify.Should().Throw<ExpressionException>().Which;
    }

    private IConfigurationBuilder Add(IConfigurationBuilder builder, params (string Key, string Value)[] values) => builder
        .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
        .AddExpressions(ExpressionMode.Expand, AddFunctions);

    private void AddFunctions(ExpressionOptions options) => options
        .AddFunc("keyring", (_, name) => $"{name};{++_runs}")
        .AddFunc("empty", _ => "")
        .AddFunc("none", _ => null);
}
