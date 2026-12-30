using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class VerifyTests
{
    private int _runs;

    public static TheoryData<IConfigurationBuilder> Builders => [new ConfigurationBuilder(), new ConfigurationManager()];

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void Without_expressions_it_is_an_error_with_the_fix(IConfigurationBuilder builder)
    {
        var error = Fail(builder.AddInMemoryCollection([new("Db", "x")]).Build());

        error.Keys.Should().BeEmpty();
        error.Message.Should().Contain("AddExpressions is missing").And.Contain("Fix: ").And.EndWith("#expressions-missing");
    }

    [Fact]
    public void A_section_is_an_error_with_the_fix()
    {
        var root = Add(new ConfigurationBuilder(), ("A:B", "x")).Build();

        Fail(root.GetSection("A")).Message.Should().Contain("call it on the root").And.EndWith("#not-the-root");
    }

    [Fact]
    public void The_argument_is_checked()
    {
        var verify = () => ((IConfiguration)null!).VerifyExpressions();

        verify.Should().Throw<ArgumentNullException>().WithParameterName("configuration");
    }

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void Correct_values_are_no_error(IConfigurationBuilder builder)
    {
        Add(builder, ("A", "~{stand}"), ("B:C", "~{config(A)}~{{x"), ("D", "x"), ("E", null)).Build().VerifyExpressions();

        _runs.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Builders), DisableDiscoveryEnumeration = true)]
    public void Every_wrong_value_is_shown_in_the_order_of_the_keys(IConfigurationBuilder builder)
    {
        var root = Add(builder, ("B", "~{none}"), ("A:10", "~{x"), ("A:2", "~{none}"), ("A:1", "~{stand}"), ("C", "x")).Build();
        root["C"] = "~{unknown}";

        var error = Fail(root);

        error.Keys.Should().Equal("A:2", "A:10", "B", "C");
        error.Message.Split(Environment.NewLine).Select(line => line[..line.IndexOf(": ", StringComparison.Ordinal)])
            .Should().Equal(error.Keys);
    }

    [Fact]
    public void The_same_mistake_is_shown_once()
    {
        var root = Add(new ConfigurationBuilder(), ("A", "~{config(C)}"), ("B", "~{config(C)}"), ("C", "~{none}")).Build();

        var error = Fail(root);

        error.Keys.Should().Equal("C");
        error.Message.Should().StartWith("C: ~{none} has no value").And.NotContain(Environment.NewLine);
    }

    [Fact]
    public void A_value_of_a_key_that_has_children_is_checked()
    {
        var root = Add(new ConfigurationBuilder(), ("A", "~{none}"), ("A:B", "x")).Build();

        Fail(root).Keys.Should().Equal("A");
    }

    [Fact]
    public void Only_the_presets_of_the_package_are_left_out()
    {
        var root = Add(
            new ConfigurationBuilder(),
            ("ConfigurationExpressions:Presets:A", "~{none}"),
            ("CONFIGURATIONEXPRESSIONS:PRESETS:B:C", "~{none}"),
            ("ConfigurationExpressions:Presets2", "~{none}"),
            ("ConfigurationExpressions:Vars:A", "~{none}"),
            ("A:ConfigurationExpressions:Presets", "~{none}"),
            ("Presets:A", "~{none}")).Build();

        Fail(root).Keys.Should().Equal(
            "A:ConfigurationExpressions:Presets",
            "ConfigurationExpressions:Presets2",
            "ConfigurationExpressions:Vars:A",
            "Presets:A");
    }

    [Fact]
    public void Each_key_of_config_with_a_later_value_is_shown_in_order()
    {
        var builder = Add(new ConfigurationBuilder(), ("Db", "~{config(Z)}~{config(Y)}~{config(X)}"), ("X", "x"), ("Y", "y"), ("Z", "z"));
        builder.AddInMemoryCollection([new("Y", "y2"), new("Z", "z2"), new("Other", "o")]);

        var error = Fail(builder.Build());

        error.Keys.Should().Equal("Y", "Z");
        error.Message.Should().NotContain("y2").And.NotContain("z2");
    }

    [Fact]
    public void A_computed_key_with_a_later_value_is_not_shown()
    {
        var builder = Add(new ConfigurationBuilder(), ("Db", "~{config(~{stand})}"), ("f1", "x"));
        builder.AddInMemoryCollection([new("f1", "y")]);

        var error = Fail(builder.Build());

        error.Keys.Should().Equal("Db");
        error.Message.Should().StartWith("Db: ~{config(~{stand})} ").And.Contain("also has a value").And
            .Contain("Source: MemoryConfigurationProvider").And.EndWith("#later-override").And.NotContain("f1");
    }

    [Fact]
    public void A_key_that_is_written_and_computed_is_shown_for_both()
    {
        var builder = Add(new ConfigurationBuilder(), ("A", "~{config(~{stand})}"), ("B", "~{config(f1)}"), ("f1", "x"));
        builder.AddInMemoryCollection([new("f1", "y")]);

        Fail(builder.Build()).Keys.Should().BeEquivalentTo("A", "f1");
    }

    [Fact]
    public void A_computed_key_that_computes_another_key_is_not_shown()
    {
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection([new("A", "~{config(~{first})}"), new("hunter2", "~{config(~{second})}"), new("T", "x")]);
        builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("first", _ => "hunter2").AddFunc("second", _ => "T"));
        builder.AddInMemoryCollection([new("T", "y")]);

        var error = Fail(builder.Build());

        error.Keys.Should().Equal("A");
        error.Message.Should().StartWith("A: ~{config(~{first})} ").And.Contain("also has a value").And.EndWith("#later-override").And
            .NotContain("hunter2").And.NotContain("second").And.NotContain(Environment.NewLine);
    }

    [Fact]
    public void Expressions_inside_a_chained_configuration_do_not_count()
    {
        var inner = Add(new ConfigurationBuilder(), ("Db", "~{stand}")).Build();
        var root = new ConfigurationBuilder().AddConfiguration(inner).Build();

        Fail(root).Message.Should().Contain("AddExpressions is missing");
    }

    [Fact]
    public void A_mistake_inside_a_later_chained_configuration_is_shown()
    {
        var inner = Add(new ConfigurationBuilder(), ("Db", "~{none}"), ("Ok", "~{stand}")).Build();
        var builder = Add(new ConfigurationBuilder(), ("Z", "~{none}"));
        builder.AddConfiguration(inner);

        Fail(builder.Build()).Keys.Should().Equal("Db", "Z");
    }

    [Fact]
    public void An_error_of_a_function_without_a_key_has_the_key_that_was_read()
    {
        var builder = Add(new ConfigurationBuilder(), ("Db", "~{inner}"));
        builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("inner", _ =>
        {
            new ConfigurationBuilder().Build().VerifyExpressions();
            return "";
        }));

        Fail(builder.Build()).Keys.Should().Equal("Db");
    }

    private static ExpressionException Fail(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        return verify.Should().Throw<ExpressionException>().Which;
    }

    private IConfigurationBuilder Add(IConfigurationBuilder builder, params (string Key, string? Value)[] values)
    {
        foreach (var (key, value) in values)
            builder.AddInMemoryCollection([new(key, value)]);
        return builder.AddExpressions(ExpressionMode.Expand, o => o
            .AddFunc("stand", _ => $"f{++_runs}")
            .AddFunc("none", _ => null));
    }
}
