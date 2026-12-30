using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class SectionNameTests
{
    [Fact]
    public void The_default_section_has_the_variables()
    {
        new ExpressionOptions().SectionName.Should().Be("ConfigurationExpressions");
        Read(_ => { }, ("ConfigurationExpressions:Vars:server", "localhost"), ("Db", "~{var(server)}")).Should().Be("localhost");
    }

    [Fact]
    public void The_old_sections_at_the_root_are_not_read()
    {
        Read(_ => { }, ("Vars:server", "localhost"), ("Db", "~{var(server) ?? none}")).Should().Be("none");
        Read(o => o.UsePresets(), ("Preset", "stage"), ("Presets:stage:Db", "s"), ("Db", "x")).Should().Be("x");
    }

    [Fact]
    public void A_root_section_with_an_old_name_is_replaced_and_checked_like_any_other()
    {
        var root = Build(o => o.AddFunc("stand", _ => "abc-50"), ("Presets:a", "~{stand}"), ("Vars:a", "~{stand}"), ("Presets:b", "~{none}"));

        root["Presets:a"].Should().Be("abc-50");
        root["Vars:a"].Should().Be("abc-50");
        var verify = root.VerifyExpressions;
        verify.Should().Throw<ExpressionException>().Which.Keys.Should().Equal("Presets:b");
    }

    [Theory]
    [InlineData("ContosoExpressions")]
    [InlineData("Contoso:Expressions")]
    public void The_application_can_choose_another_section(string section)
    {
        Read(
            o => o.UsePresets().SectionName = section,
            ($"{section}:Vars:server", "localhost"),
            ($"{section}:Preset", "stage"),
            ($"{section}:Presets:stage:Db", "~{var(server)}/~{preset}"),
            ("ConfigurationExpressions:Vars:server", "wrong"),
            ("ConfigurationExpressions:Preset", "wrong"),
            ("Db", "x")).Should().Be("localhost/stage");
    }

    [Fact]
    public void The_presets_of_another_section_are_not_checked()
    {
        var root = Build(
            o => o.UsePresets().SectionName = "Contoso:Expressions",
            ("Contoso:Expressions:Presets:a:Db", "~{none}"),
            ("Db", "x"));

        root.VerifyExpressions();
    }

    [Fact]
    public void A_missing_variable_names_the_real_section()
    {
        var error = Fail(() => Read(o => o.SectionName = "ContosoExpressions", ("Db", "~{var(server)}")));

        error.Message.Should().Contain("the key ContosoExpressions:Vars:server is not set").And
            .Contain("Fix: add ContosoExpressions:Vars:server");
    }

    [Fact]
    public void An_empty_variable_name_names_the_real_section() =>
        Fail(() => Read(o => o.SectionName = "ContosoExpressions", ("Db", "~{var('')}"))).Message.Should()
            .Contain("~{var(Domain)} reads ContosoExpressions:Vars:Domain");

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(":")]
    [InlineData("a:")]
    [InlineData(":a")]
    [InlineData("a::b")]
    public void A_name_with_an_empty_part_is_an_error_at_the_registration(string name)
    {
        var set = () => Build(o => o.SectionName = name);
        var add = () => Build(o => o.AddExtension<NamedExtension>(x => x.Name = name));

        set.Should().Throw<ArgumentException>().Which.Message.Should().Contain("Fix: ").And.EndWith("#section-name");
        add.Should().Throw<ArgumentException>().Which.Message.Should().Contain("Fix: ").And.EndWith("#section-name");
    }

    [Fact]
    public void Null_is_an_error()
    {
        var set = () => new ExpressionOptions().SectionName = null!;

        set.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void An_extension_chooses_the_section_for_its_application() =>
        Read(
            o => o.AddExtension<NamedExtension>(x => x.Name = "Contoso"),
            ("Contoso:Vars:server", "localhost"),
            ("Db", "~{var(server)}")).Should().Be("localhost");

    [Theory]
    [InlineData("Application", true)]
    [InlineData("Application", false)]
    [InlineData("ConfigurationExpressions", true)]
    public void The_name_of_the_application_wins_in_any_order(string name, bool isFirst)
    {
        Read(
            o =>
            {
                if (isFirst)
                    o.SectionName = name;
                o.AddExtension<NamedExtension>(x => x.Name = "Contoso").AddExtension<OtherExtension>(x => x.Name = "Retail");
                if (!isFirst)
                    o.SectionName = name;
            },
            ($"{name}:Vars:server", "localhost"),
            ("Db", "~{var(server)}")).Should().Be("localhost");
    }

    [Fact]
    public void Two_extensions_with_different_names_are_an_error_that_names_both()
    {
        var error = Fail(() => Build(o => o
            .AddExtension<NamedExtension>(x => x.Name = "Contoso")
            .AddExtension<OtherExtension>(x => x.Name = "Retail")));

        error.Message.Should().Contain("'Contoso' by Named").And.Contain("'Retail' by Other").And
            .Contain("Fix: ").And.EndWith("#section-name");
    }

    [Fact]
    public void Two_extensions_with_the_same_name_are_no_error() =>
        Read(
            o => o.AddExtension<NamedExtension>(x => x.Name = "Contoso").AddExtension<OtherExtension>(x => x.Name = "CONTOSO"),
            ("Contoso:Vars:server", "localhost"),
            ("Db", "~{var(server)}")).Should().Be("localhost");

    [Fact]
    public void A_second_call_can_change_the_section_and_a_failed_one_does_not()
    {
        var builder = new ConfigurationManager();
        builder.AddInMemoryCollection(Values(("A:Vars:x", "a"), ("B:Vars:x", "b"), ("C:Vars:x", "c"), ("Db", "~{var(x)}")));
        builder.AddExpressions(ExpressionMode.Expand, o => o.SectionName = "A");
        builder["Db"].Should().Be("a");

        builder.AddExpressions(ExpressionMode.Expand, _ => { });
        builder["Db"].Should().Be("a");

        builder.AddExpressions(ExpressionMode.Expand, o => o.SectionName = "B");
        builder["Db"].Should().Be("b");

        var add = () => builder.AddExpressions(ExpressionMode.Expand, o =>
        {
            o.SectionName = "C";
            throw new TimeoutException();
        });
        add.Should().Throw<TimeoutException>();
        builder["Db"].Should().Be("b");
    }

    [Fact]
    public void A_conflict_in_a_second_call_changes_nothing()
    {
        var builder = new ConfigurationManager();
        builder.AddInMemoryCollection(Values(("Contoso:Vars:x", "a"), ("Db", "~{var(x)}")));
        builder.AddExpressions(ExpressionMode.Expand, o => o.AddExtension<NamedExtension>(x => x.Name = "Contoso"));

        Fail(() => builder.AddExpressions(ExpressionMode.Expand, o => o.AddExtension<OtherExtension>(x => x.Name = "Retail")));

        builder["Db"].Should().Be("a");
        builder.AddExpressions(ExpressionMode.Expand, _ => { });
        builder["Db"].Should().Be("a");
    }

    private static ExpressionException Fail(Func<object?> act) => act.Should().Throw<ExpressionException>().Which;

    private static string? Read(Action<ExpressionOptions> configure, params (string Key, string Value)[] values) =>
        Build(configure, values)["Db"];

    private static IConfigurationRoot Build(Action<ExpressionOptions> configure, params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(Values(values))
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.AddFunc("none", _ => null);
                configure(o);
            })
            .Build();

    private static IEnumerable<KeyValuePair<string, string?>> Values(params (string Key, string Value)[] values) =>
        values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value));

    private abstract class SectionExtension : ExpressionExtension<ExpressionContext>
    {
        public string? Name { get; set; }

        protected override string? SectionName => Name;

        protected override ExpressionContext CreateContext(ExpressionContext context) => context;

        protected internal override void AddBuiltIns()
        {
        }
    }

    private sealed class NamedExtension : SectionExtension;

    private sealed class OtherExtension : SectionExtension;
}
