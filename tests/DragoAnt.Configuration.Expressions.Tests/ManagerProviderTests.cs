using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class ManagerProviderTests : ProviderTests
{
    [Fact]
    public void Removed_and_inserted_sources_are_seen()
    {
        AddValue("Db", "r-~{stand}");
        var source = Builder.Sources[^1];
        var root = AddStand().Build();
        root["Db"].Should().Be("r-f1");

        Builder.Sources.Remove(source);
        root["Db"].Should().BeNull();

        Builder.Sources.Insert(0, new TestSource("Db", "i-~{stand}"));
        root["Db"].Should().Be("i-f1");
        Runs.Should().Be(1);
    }

    [Theory]
    [InlineData("b", "b")]
    [InlineData("b-~{stand}", "b-f1")]
    public void Config_reads_the_value_of_a_later_source(string later, string expected)
    {
        AddValue("Db", "~{config(Domain)}");
        AddValue("Domain", "a");
        var root = AddStand().Build();
        root["Db"].Should().Be("a");

        AddValue("Domain", later);

        root["Db"].Should().Be(expected);
    }

    [Fact]
    public void A_second_call_after_a_later_source_loads_no_source_again()
    {
        AddJson("""{"Db":"~{stand}","Plain":"~{stand}"}""");
        var source = new TestSource("Early", "~{stand}");
        Builder.Add(source);
        var root = AddStand().Build();
        root["Set"] = "set-~{stand}";
        AddValue("Late", "~{stand}-~{next}");
        AddValue("Plain", "plain");
        var providers = root.Providers.ToList();

        Add(o => o.AddFunc("next", _ => "n"));

        source.Loads.Should().Be(1);
        root.Providers.Take(providers.Count).Should().Equal(providers);
        new[] { "Db", "Early", "Set", "Late", "Plain" }.Select(key => root[key]).Should().Equal("f1", "f1", "set-f1", "f1-n", "plain");
        Runs.Should().Be(1);
    }

    [Fact]
    public void A_second_call_changes_the_mode_of_all_values()
    {
        AddValue("Db", "~{stand}");
        var root = AddStand().Build();
        AddValue("Late", "~{stand}");

        Add(_ => { }, ExpressionMode.Verify);

        Fail(root, "Db").Message.Should().Contain("is not allowed");
        Fail(root, "Late").Message.Should().Contain("is not allowed");
        Runs.Should().Be(0);
    }

    [Fact]
    public void A_third_call_reads_the_sources_added_before_it()
    {
        AddValue("Db", "~{config(Domain)}");
        AddValue("Domain", "a");
        AddStand();
        AddValue("Domain", "b-~{stand}");
        Add(_ => { });
        AddValue("Domain", "c-~{stand}~{{x}");

        var root = Add(_ => { }).Build();

        root["Db"].Should().Be("c-f1~{x}");
        root["Domain"].Should().Be("c-f1~{x}");
        root.VerifyExpressions();
    }

    [Fact]
    public void A_listener_never_sees_raw_text_during_a_second_call()
    {
        AddValue("Db", "~{stand}~{{x}");
        var root = AddStand().Build();
        AddValue("Other", "x");
        List<string?> seen = [];
        using var registration = ChangeToken.OnChange(root.GetReloadToken, () => seen.Add(root["Db"]));

        Add(o => o.AddFunc("next", _ => "n"));

        seen.Should().NotBeEmpty().And.AllBe("f1~{x}");
    }

    protected override IConfigurationBuilder CreateBuilder() => new ConfigurationManager();
}
