using System.Text;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Presets;

/// <summary>A text on the section of the presets or on a preset has no effect, so it is an error and not silence.</summary>
public sealed class PresetSectionTests
{
    private const string Section = "ConfigurationExpressions:Presets";
    private const string Secret = "hunter2";

    [Theory]
    [InlineData(Section)]
    [InlineData($"{Section}:stage")]
    [InlineData($"{Section}:other")]
    public void A_text_is_an_error_in_every_mode_that_names_the_right_key(string key)
    {
        foreach (var mode in new[] { ExpressionMode.Expand, ExpressionMode.Reject })
        {
            var error = Fail(Build(o => o.UsePresets(), mode, ("Db", "x"), ($"{Section}:stage:Db", "s"), (key, Secret)));

            error.Keys.Should().Equal(key);
            error.Mistakes.Should().ContainSingle().Which.Code.Should().Be("preset-section");
            error.Message.Should().StartWith($"{key}: ").And.Contain("Source: MemoryConfigurationProvider.").And
                .Contain("Fix: ").And.Contain("into ConfigurationExpressions:Preset ").And.NotContain(Secret);
        }
    }

    [Fact]
    public void A_text_in_an_environment_variable_and_in_a_later_source_is_found()
    {
        var builder = new ConfigurationBuilder().AddInMemoryCollection([new($"{Section}:stage:Db", "s")]);
        builder.Add(new FakeEnvironment((Section, "stage")));
        builder.AddExpressions(ExpressionMode.Expand, o => o.UsePresets());
        builder.AddInMemoryCollection([new($"{Section}:stage", "x")]);

        var error = Fail(builder.Build());

        error.Keys.Should().BeEquivalentTo(Section, $"{Section}:stage");
        error.Message.Should().Contain("Source: FakeEnvironment.");
    }

    [Theory]
    [InlineData("Contoso:Stage", "ConfigurationExpressions", "Contoso:Stage")]
    [InlineData(null, "Contoso", "Contoso:Preset")]
    public void The_fix_names_the_key_that_really_chooses(string? presetKey, string section, string shown)
    {
        var error = Fail(Build(
            o => (presetKey is null ? o.UsePresets() : o.UsePresets(presetKey)).SectionName = section,
            ExpressionMode.Expand,
            ($"{section}:Presets", "stage")));

        error.Keys.Should().Equal($"{section}:Presets");
        error.Message.Should().Contain($"into {shown} ");
    }

    [Theory]
    [InlineData("""{"Presets":""}""")]
    [InlineData("""{"Presets":null}""")]
    [InlineData("""{"Presets":{}}""")]
    [InlineData("""{"Presets":[]}""")]
    [InlineData("""{"Presets":{"stage":""}}""")]
    [InlineData("""{"Presets":{"stage":null}}""")]
    [InlineData("""{"Presets":{"stage":{}}}""")]
    [InlineData("""{"Presets":{"stage":[]}}""")]
    public void An_empty_value_an_empty_object_and_an_empty_list_are_not_a_text(string json) => new ConfigurationBuilder()
        .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes($$"""{"ConfigurationExpressions":{{json}}}""")))
        .AddExpressions(ExpressionMode.Expand, o => o.UsePresets())
        .Build()
        .VerifyExpressions();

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
