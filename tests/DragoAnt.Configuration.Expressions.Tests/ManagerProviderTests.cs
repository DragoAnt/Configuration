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

    [Fact]
    public void Config_reads_the_value_of_a_later_source()
    {
        AddValue("Db", "~{config(Domain)}");
        AddValue("Domain", "a");
        var root = AddStand().Build();
        root["Db"].Should().Be("a");

        AddValue("Domain", "b-~{stand}");

        root["Db"].Should().Be("b-f1");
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
