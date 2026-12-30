using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The check that returns its mistakes, of all values or of one section.</summary>
public sealed class FindMistakesTests
{
    private const string Vars = "ConfigurationExpressions:Vars";
    private const string Presets = "ConfigurationExpressions:Presets";

    private readonly List<string> _calls = [];

    public static TheoryData<IConfigurationBuilder> Builders => [new ConfigurationBuilder(), new ConfigurationManager()];

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void It_returns_the_mistakes_that_the_check_throws(IConfigurationBuilder builder)
    {
        var root = Add(builder, ("B", "~{none}"), ("A", "~{config(Missing)}"), ("C", "~{x"), ("D", "~{call(d)}"), ($"{Vars}:Typo", "x")).Build();

        var mistakes = root.FindExpressionMistakes();

        mistakes.Select(mistake => (mistake.Code, mistake.Key)).Should().Equal(
            ("unused-variable", $"{Vars}:Typo"), ("key-not-set", "A"), ("no-value", "B"), ("syntax", "C"));
        var verify = root.VerifyExpressions;
        verify.Should().Throw<ExpressionException>().Which.Mistakes.Should().BeEquivalentTo(mistakes, o => o.WithStrictOrdering());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("D")]
    [InlineData("Missing")]
    public void Correct_values_have_no_mistakes(string? section) =>
        Add(new ConfigurationBuilder(), ("D", "~{call(d)}")).Build().FindExpressionMistakes(section).Should().BeEmpty();

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void Only_the_section_is_checked_and_only_its_functions_run(IConfigurationBuilder builder)
    {
        var root = Add(
            builder,
            ("Orders", "~{none}"),
            ("Orders:Db", "~{call(orders)}~{none}"),
            ("Orders:Db:Host", "~{config(Shared:Host)}"),
            ("Orders2", "~{call(orders2)}~{none}"),
            ("Retail:Db", "~{call(retail)}~{none}"),
            ("Shared:Host", "~{call(shared)}~{none}"),
            ($"{Vars}:Typo", "x")).Build();

        root.FindExpressionMistakes("orders").Select(mistake => (mistake.Code, mistake.Key?.ToUpperInvariant())).Should().Equal(
            ("no-value", "ORDERS"), ("no-value", "ORDERS:DB"), ("no-value", "SHARED:HOST"));

        _calls.Should().Equal("orders", "shared");
        root.FindExpressionMistakes("Orders:Db:Host").Select(mistake => mistake.Key).Should().Equal("Shared:Host");
    }

    [Fact]
    public void Unused_variables_and_unknown_settings_of_other_sections_do_not_count()
    {
        var root = Add(
            new ConfigurationBuilder(),
            ("Orders", "~{call(orders)}"),
            ($"{Vars}:Typo", "x"),
            ("ConfigurationExpressions:Var", "x")).Build();

        root.FindExpressionMistakes("Orders").Should().BeEmpty();
        root.FindExpressionMistakes("ConfigurationExpressions").Select(mistake => mistake.Code).Should().Equal("unknown-setting");
        root.FindExpressionMistakes().Should().HaveCount(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_later_value_counts_only_for_the_section_whose_values_read_the_key(bool isWholeCheckFirst)
    {
        var root = Add(
            new ConfigurationBuilder(),
            ("Orders", "~{config(Host)}"),
            ("Retail", "~{config(Port)}~{config(~{name})}"),
            ("Host", "h"),
            ("Port", "p"),
            ("Computed", "c")).AddInMemoryCollection([new("Host", "h2"), new("Port", "p2"), new("Computed", "c2")]).Build();
        if (isWholeCheckFirst)
            root.FindExpressionMistakes().Select(mistake => mistake.Key).Should().Equal("Host", "Port", "Retail");

        root.FindExpressionMistakes("Orders").Select(mistake => (mistake.Code, mistake.Key)).Should().Equal(("later-override", "Host"));
        root.FindExpressionMistakes("Retail").Select(mistake => (mistake.Code, mistake.Key)).Should().Equal(
            ("later-override", "Port"), ("later-override", "Retail"));
    }

    [Fact]
    public void A_wrong_choice_of_the_preset_counts_for_every_section()
    {
        var root = AddWithPresets(("ConfigurationExpressions:Preset", "typo"), ("Orders", "x"), ($"{Presets}:stage:Orders", "s")).Build();

        root.FindExpressionMistakes("Orders").Select(mistake => (mistake.Code, mistake.Key)).Should().Equal(
            ("unknown-preset", "ConfigurationExpressions:Preset"));
    }

    [Fact]
    public void The_values_of_the_preset_are_checked_in_their_section()
    {
        var builder = AddWithPresets(
            ("ConfigurationExpressions:Preset", "stage"),
            ("Orders:Db", "x"),
            ($"{Presets}:stage:Orders:Db", "~{none}"),
            ($"{Presets}:stage:Retail", "~{call(retail)}~{none}"));
        builder.AddInMemoryCollection([new($"{Presets}:stage:Retail", "late")]);
        var root = builder.Build();

        root.FindExpressionMistakes("Orders").Select(mistake => (mistake.Code, mistake.Key)).Should().Equal(("no-value", "Orders:Db"));
        root.FindExpressionMistakes(Presets).Should().BeEmpty("the presets are read through the keys that they change");
        root.FindExpressionMistakes("Retail").Select(mistake => mistake.Code).Should().Equal("later-source", "no-value");
    }

    [Fact]
    public void A_configuration_without_expressions_is_a_mistake_and_no_exception()
    {
        var mistake = new ConfigurationBuilder().Build().FindExpressionMistakes("Orders").Should().ContainSingle().Which;

        mistake.Code.Should().Be("expressions-missing");
        mistake.Key.Should().BeNull();
    }

    [Fact]
    public void A_source_after_expressions_that_must_be_last_is_a_mistake_and_no_exception()
    {
        var manager = new ConfigurationManager();
        manager.AddExpressions(ExpressionMode.Expand, o => o.MustBeLast = true);
        manager.AddInMemoryCollection([new("A", "x")]);

        manager.FindExpressionMistakes().Select(mistake => mistake.Code).Should().Equal("must-be-last");
    }

    [Fact]
    public void The_arguments_are_checked()
    {
        var withoutConfiguration = () => ((IConfigurationRoot)null!).FindExpressionMistakes();
        var withEmptySection = () => new ConfigurationBuilder().Build().FindExpressionMistakes("");

        withoutConfiguration.Should().Throw<ArgumentNullException>().WithParameterName("configuration");
        withEmptySection.Should().Throw<ArgumentException>().WithParameterName("section");
    }

    private IConfigurationBuilder AddWithPresets(params (string Key, string Value)[] values) =>
        Add(new ConfigurationBuilder(), values).AddExpressions(o => o.UsePresets());

    private IConfigurationBuilder Add(IConfigurationBuilder builder, params (string Key, string Value)[] values) => builder
        .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
        .AddExpressions(ExpressionMode.Expand, o => o
            .AddFunc("none", _ => null)
            .AddFunc("name", _ => "Computed")
            .AddFunc("call", (_, name) =>
            {
                _calls.Add(name);
                return name;
            }));
}
