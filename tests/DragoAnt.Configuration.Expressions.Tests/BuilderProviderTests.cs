using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class BuilderProviderTests : ProviderTests
{
    [Fact]
    public void A_source_inserted_later_is_an_error_until_the_expressions_are_added_again()
    {
        AddStand();
        Builder.Sources.Insert(0, new TestSource("Db", "~{stand}"));

        var build = () => Builder.Build();

        var error = build.Should().Throw<ExpressionException>().Which;
        error.Keys.Should().BeEmpty();
        error.Message.Should().Contain(nameof(TestSource)).And.Contain("Fix: ").And.Contain("AddExpressions").And.Contain("Docs: ");
        Add(_ => { }).Build()["Db"].Should().Be("f1");
    }

    [Fact]
    public void A_second_call_that_moves_works_with_a_stream_source()
    {
        AddJson("""{"Db":"~{stand}"}""");
        AddStand();
        AddValue("Later", "~{next}");

        var root = Add(o => o.AddFunc("next", _ => "n")).Build();

        root["Db"].Should().Be("f1");
        root["Later"].Should().Be("n");
    }

    [Fact]
    public void Config_reads_only_the_earlier_sources()
    {
        AddValue("Db", "~{config(Domain)}");
        AddValue("Domain", "a");
        AddStand();
        AddValue("Domain", "b");
        var root = Builder.Build();

        root["Db"].Should().Be("a");
        root["Domain"].Should().Be("b");
    }

    [Fact]
    public void Each_built_configuration_has_its_own_values_results_and_mode()
    {
        AddValue("Db", "~{stand}");
        var first = AddStand().Build();
        var second = Builder.Build();

        first["Db"].Should().Be("f1");
        second["Db"].Should().Be("f2");

        second["Db"] = "x";
        Add(_ => { }, ExpressionMode.Reject);
        first["Db"].Should().Be("f1");
        Fail(Builder.Build(), "Db").Message.Should().Contain("is not allowed");
    }

    protected override IConfigurationBuilder CreateBuilder() => new ConfigurationBuilder();
}
