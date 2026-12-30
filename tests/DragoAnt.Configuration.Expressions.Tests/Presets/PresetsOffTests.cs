using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Presets;

/// <summary>Keys of the presets that have no effect are an error and not silence.</summary>
public sealed class PresetsOffTests
{
    private const string Secret = "hunter2";

    [Theory]
    [InlineData("ConfigurationExpressions:Preset", "ConfigurationExpressions:Preset")]
    [InlineData("ConfigurationExpressions:Presets:stage:Db", "ConfigurationExpressions:Presets")]
    [InlineData("ConfigurationExpressions:Presets:stage:ConfigurationExpressions:Vars:A", "ConfigurationExpressions:Presets")]
    [InlineData("ConfigurationExpressions:Presets", "ConfigurationExpressions:Presets")]
    public void Without_UsePresets_the_key_is_an_error_in_every_mode(string key, string shown)
    {
        foreach (var mode in new[] { ExpressionMode.Expand, ExpressionMode.Reject })
        {
            var error = Fail(Build(_ => { }, mode, (key, Secret)));

            error.Keys.Should().Equal(shown);
            error.Mistakes.Should().ContainSingle().Which.Code.Should().Be("presets-off");
            error.Message.Should().StartWith($"{shown}: the presets are off, so this key has no effect.").And
                .Contain("Source: MemoryConfigurationProvider.").And.Contain("Fix: call o.UsePresets()").And.NotContain(Secret);
        }
    }

    [Fact]
    public void Each_source_has_one_error_for_all_its_presets()
    {
        var builder = new ConfigurationBuilder()
            .AddInMemoryCollection([
                new("ConfigurationExpressions:Preset", "a"),
                new("ConfigurationExpressions:Presets:a:X", "x"),
                new("ConfigurationExpressions:Presets:b:Y", "y")]);
        builder.Add(new FakeEnvironment(("ConfigurationExpressions:Presets:a:X", "x")));
        builder.AddExpressions(ExpressionMode.Expand, _ => { });

        Fail(builder.Build()).Mistakes.Select(mistake => mistake.Key).Should().Equal(
            "ConfigurationExpressions:Preset", "ConfigurationExpressions:Presets", "ConfigurationExpressions:Presets");
    }

    [Fact]
    public void The_error_has_the_real_name_of_the_section() =>
        Fail(Build(o => o.SectionName = "Contoso", ExpressionMode.Expand, ("Contoso:Preset", "a"), ("ConfigurationExpressions:Preset", "a")))
            .Keys.Should().Equal("Contoso:Preset");

    [Fact]
    public void The_preset_of_the_package_is_an_error_when_another_key_chooses()
    {
        var error = Fail(Build(
            o => o.UsePresets("Contoso:Stage"),
            ExpressionMode.Expand,
            ("Contoso:Stage", "a"),
            ("ConfigurationExpressions:Preset", Secret),
            ("ConfigurationExpressions:Presets:a:X", "x")));

        error.Keys.Should().Equal("ConfigurationExpressions:Preset");
        error.Code.Should().Be("presets-off");
        error.Message.Should().Contain("the key Contoso:Stage chooses the preset, so this key has no effect.").And
            .Contain("o.UsePresets()").And.NotContain(Secret);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Contoso:Stage")]
    [InlineData("configurationexpressions:preset")]
    public void Nothing_that_has_an_effect_is_an_error(string? key) => Build(
        o => _ = key is null ? o.UsePresets() : o.UsePresets(key),
        ExpressionMode.Expand,
        (key ?? "ConfigurationExpressions:Preset", "a"),
        ("ConfigurationExpressions:Presets:a:X", "x")).VerifyExpressions();

    [Fact]
    public void An_empty_choice_is_no_error() =>
        Build(_ => { }, ExpressionMode.Expand, ("ConfigurationExpressions:Preset", "")).VerifyExpressions();

    [Fact]
    public void The_function_preset_names_the_call_that_is_missing()
    {
        var error = Fail(Build(_ => { }, ExpressionMode.Expand, ("Db", "a-~{preset}")));

        error.Code.Should().Be("unknown-function");
        error.Message.Should().Contain("position 2").And.Contain("the presets are off").And.Contain("Fix: call o.UsePresets()").And
            .NotContain("AddFunc");
    }

    private static ExpressionException Fail(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        return verify.Should().Throw<ExpressionException>().Which;
    }

    private static IConfigurationRoot Build(
        Action<ExpressionOptions> configure,
        ExpressionMode mode,
        params (string Key, string Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
        .AddExpressions(mode, configure)
        .Build();
}
