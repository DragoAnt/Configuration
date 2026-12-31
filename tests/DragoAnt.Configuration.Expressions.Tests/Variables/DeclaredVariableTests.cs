using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Variables;

/// <summary>Variables that code declares with AddVar.</summary>
public sealed class DeclaredVariableTests
{
    private const string Vars = "ConfigurationExpressions:Vars";
    private const string Here = "DragoAnt.Configuration.Expressions.Tests";

    public static TheoryData<IConfigurationBuilder> Builders => [new ConfigurationBuilder(), new ConfigurationManager()];

    [Fact]
    public void A_declared_variable_can_be_unused_in_any_letter_case()
    {
        var root = Build(o => o.AddVar("Db:Host", "the server"), ($"{Vars}:db:host", "db1"));

        root.VerifyExpressions();
        root[$"{Vars}:Db:Host"].Should().Be("db1");
    }

    [Fact]
    public void An_extension_declares_a_variable() =>
        Build(o => o.AddExtension<ContosoExtension>(x => x.AddVar("Region", "the region")), ($"{Vars}:Region", "eu")).VerifyExpressions();

    [Fact]
    public void A_declared_name_is_in_the_list_of_known_names() =>
        Fail(Build(o => o.AddVar("Region", "the region"), ($"{Vars}:Regoin", "eu")))
            .Message.Should().Contain("Did you mean Region?").And.Contain("Known: Region.");

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void The_default_counts_for_code_and_for_expressions(IConfigurationBuilder builder)
    {
        builder.AddInMemoryCollection([new("Main", "Server=~{var(Db:Host)}")]);
        var root = Add(builder, o => o.AddVar("Db:Host", "the server", "localhost").AddVar("Empty", "nothing", "")).Build();

        root["Main"].Should().Be("Server=localhost");
        root[$"{Vars}:Db:Host"].Should().Be("localhost");
        root[$"{Vars}:Empty"].Should().BeEmpty();
        root.GetSection(Vars).GetChildren().Select(child => child.Key).Should().BeEquivalentTo("Db", "Empty");
        root.GetSection($"{Vars}:Db").GetChildren().Select(child => child.Value).Should().Equal("localhost");
        root.VerifyExpressions();
    }

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void A_value_from_the_configuration_wins_over_the_default(IConfigurationBuilder builder)
    {
        builder.AddInMemoryCollection([new("Main", "~{var(Host)}"), new($"{Vars}:HOST", "db1")]);
        var root = Add(builder, o => o.AddVar("Host", "the server", "localhost")).Build();

        root["Main"].Should().Be("db1");
        root[$"{Vars}:Host"].Should().Be("db1");
        root.GetSection(Vars).GetChildren().Should().ContainSingle();
    }

    [Fact]
    public void A_chosen_preset_wins_over_the_default()
    {
        var root = Build(
            o => o.UsePresets().AddVar("Host", "the server", "localhost"),
            ("ConfigurationExpressions:Preset", "stage"),
            ($"ConfigurationExpressions:Presets:stage:{Vars}:Host", "db2"),
            ("Main", "~{var(Host)}"));

        root["Main"].Should().Be("db2");
        root[$"{Vars}:Host"].Should().Be("db2");
        root.VerifyExpressions();
    }

    [Fact]
    public void A_default_can_have_an_expression_and_uses_its_variables()
    {
        var root = Build(o => o.AddVar("Url", "the address", "https://~{var(Domain)}"), ($"{Vars}:Domain", "contoso.example"));

        root[$"{Vars}:Url"].Should().Be("https://contoso.example");
        root.VerifyExpressions();
    }

    [Fact]
    public void A_default_counts_in_every_mode() =>
        Build(new ConfigurationBuilder(), o => o.AddVar("Host", "the server", "localhost"), ExpressionMode.Reject)[$"{Vars}:Host"]
            .Should().Be("localhost");

    [Fact]
    public void A_missing_variable_shows_its_description()
    {
        var error = Fail(Build(o => o.AddVar("Host", "the server of the database"), ("Main", "~{var(Host)}")));

        error.Code.Should().Be("key-not-set");
        error.Message.Should().Contain($"the key {Vars}:Host is not set. It is: the server of the database.").And
            .Contain($"Fix: add {Vars}:Host").And.NotContain("Did you mean");
    }

    [Fact]
    public void A_typo_in_a_variable_suggests_only_the_name()
    {
        var error = Fail(Build(o => o.AddVar("Domain", "the domain name", "contoso.example"), ("Main", "~{var(Domian)}")));

        error.Code.Should().Be("key-not-set");
        error.Message.Should().Contain("Did you mean Domain?").And.NotContain("contoso.example").And.NotContain("the domain name");
    }

    [Fact]
    public void A_missing_variable_with_no_near_name_gets_no_suggestion()
    {
        var error = Fail(Build(o => o.AddVar("Domain", "the domain name", "contoso.example"), ("Main", "~{var(Queue)}")));

        error.Code.Should().Be("key-not-set");
        error.Message.Should().NotContain("Did you mean").And.NotContain("contoso.example");
    }

    [Theory]
    [InlineData("~{var('Domian')}")]
    [InlineData("~{var(~{config(Name)})}")]
    public void A_hidden_variable_gets_no_suggestion(string text)
    {
        var error = Fail(Build(o => o.AddVar("Domain", "the domain name", "contoso.example"), ("Name", "Domian"), ("Main", text)));

        error.Code.Should().Be("key-not-set");
        error.Message.Should().Contain("The key is not shown").And.NotContain("Did you mean").And
            .NotContain("Domian").And.NotContain("Domain").And.NotContain("contoso.example");
    }

    [Fact]
    public void A_declared_variable_that_nobody_sets_or_uses_is_no_error() =>
        Build(o => o.AddVar("Host", "the server"), ("A", "x")).VerifyExpressions();

    [Fact]
    public void A_second_declaration_is_a_conflict_that_names_both()
    {
        var options = new ExpressionOptions().AddVar("Host", "the server");

        var again = () => options.AddVar("HOST", "the server");
        var extension = () => options.AddExtension<ContosoExtension>(x => x.AddVar("host", "the server"));

        var error = again.Should().Throw<ExpressionException>().Which;
        error.Code.Should().Be("name-conflict");
        error.Message.Should().Contain("variable 'Host' is declared by AddVar and AddVar").And
            .Contain("Fix: keep one o.AddVar for each variable.").And.NotContain("WithSchema");
        extension.Should().Throw<ExpressionException>().Which.Message.Should().Contain("variable 'Host' is declared by AddVar and Contoso");
    }

    [Fact]
    public void A_conflict_declares_nothing()
    {
        var builder = new ConfigurationManager();
        Add(builder, o => o.AddVar("Host", "the server", "localhost"));

        var add = () => Add(builder, o => o.AddVar("Port", "the port", "5432").AddVar("Host", "the server", "db1"));

        add.Should().Throw<ExpressionException>();
        builder[$"{Vars}:Host"].Should().Be("localhost");
        builder[$"{Vars}:Port"].Should().BeNull();
    }

    [Fact]
    public void A_second_call_adds_its_variables()
    {
        var builder = new ConfigurationManager();
        Add(builder, o => o.AddVar("Host", "the server", "localhost"));
        Add(builder, o => o.AddVar("Port", "the port", "5432").SectionName = "Contoso");

        builder["Contoso:Vars:Host"].Should().Be("localhost");
        builder["Contoso:Vars:Port"].Should().Be("5432");
        builder[$"{Vars}:Host"].Should().BeNull();
    }

    [Fact]
    public void A_schema_and_a_rename_do_not_change_a_variable()
    {
        var root = Build(
            o => o.WithSchema("co", x => x.AddVar("Host", "the server", "localhost"))
                .Rename("stand", "stand2", x => x.AddFunc("stand", _ => "").AddVar("stand", "the stand", "abc-50")),
            ("Main", "~{var(Host)}~{var(stand)}"));

        root["Main"].Should().Be("localhostabc-50");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(":a")]
    [InlineData("a::b")]
    public void A_name_that_no_key_can_have_is_an_error(string name)
    {
        var add = () => new ExpressionOptions().AddVar(name, "x");

        var error = add.Should().Throw<ArgumentException>().Which;
        error.Message.Should().Contain("Fix: ").And.EndWith("#bad-name");
        error.Data["Code"].Should().Be("bad-name");
    }

    [Fact]
    public void The_name_and_the_description_are_required()
    {
        var name = () => new ExpressionOptions().AddVar(null!, "x");
        var description = () => new ExpressionOptions().AddVar("Host", " ");

        name.Should().Throw<ArgumentNullException>();
        description.Should().Throw<ArgumentException>().WithParameterName("description");
    }

    private static ExpressionException Fail(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        return verify.Should().Throw<ExpressionException>().Which;
    }

    private static IConfigurationRoot Build(Action<ExpressionOptions> configure, params (string Key, string Value)[] values) =>
        Build(
            new ConfigurationBuilder().AddInMemoryCollection(
                values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value))),
            configure,
            ExpressionMode.Expand);

    private static IConfigurationRoot Build(IConfigurationBuilder builder, Action<ExpressionOptions> configure, ExpressionMode mode) =>
        builder.AddExpressions(mode, configure).Build();

    private static IConfigurationBuilder Add(IConfigurationBuilder builder, Action<ExpressionOptions> configure) =>
        builder.AddExpressions(ExpressionMode.Expand, configure);
}
