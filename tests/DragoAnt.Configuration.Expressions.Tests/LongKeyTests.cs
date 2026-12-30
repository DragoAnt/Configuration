using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Everybody who can set an environment variable can write a key with many parts; it must not end the process.</summary>
public sealed class LongKeyTests
{
    private const int Parts = 20_000;

    private static readonly string LongKey = string.Join(":", Enumerable.Repeat("A", Parts));

    [Fact]
    public void A_key_with_very_many_parts_does_not_overflow_the_stack()
    {
        var root = Build(_ => { }, (LongKey, "x"));

        root.VerifyExpressions();

        root[LongKey].Should().Be("x");
    }

    [Fact]
    public void A_preset_with_very_many_parts_does_not_overflow_the_stack()
    {
        var root = Build(
            o => o.UsePresets(),
            ("ConfigurationExpressions:Preset", "a"),
            ($"ConfigurationExpressions:Presets:a:{LongKey}", "x"));

        root[LongKey].Should().Be("x");
    }

    private static IConfigurationRoot Build(Action<ExpressionOptions> configure, params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().Add(new FakeEnvironment(values)).AddExpressions(ExpressionMode.Expand, configure).Build();
}
