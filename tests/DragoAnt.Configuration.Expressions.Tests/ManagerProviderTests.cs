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
    public void A_second_call_that_must_move_with_a_stream_source_is_an_error_and_changes_nothing()
    {
        AddJson("""{"Db":"~{stand}"}""");
        var root = AddStand().Build();
        AddValue("Later", "x");
        var sources = Builder.Sources.ToList();
        var providers = root.Providers.ToList();
        var configured = false;

        var add = () => Add(_ => configured = true, ExpressionMode.Verify);

        var error = add.Should().Throw<ExpressionException>().Which;
        error.Keys.Should().BeEmpty();
        error.Message.Should().Contain("JsonStreamConfigurationSource").And.Contain("Fix: ").And
            .EndWith("Docs: https://dragoant.github.io/Configuration/errors/#stream-source");
        configured.Should().BeFalse();
        Builder.Sources.Should().Equal(sources);
        root.Providers.Should().Equal(providers);
        root["Db"].Should().Be("f1");
    }

    [Fact]
    public void A_second_call_that_does_not_move_works_with_a_stream_source()
    {
        AddJson("""{"Db":"~{stand}-~{next}"}""");
        AddStand();

        Add(o => o.AddFunc("next", _ => "n"));

        Builder.Build()["Db"].Should().Be("f1-n");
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
