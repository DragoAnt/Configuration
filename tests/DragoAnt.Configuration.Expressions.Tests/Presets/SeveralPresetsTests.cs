using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Presets;

public sealed class BuilderSeveralPresetsTests() : SeveralPresetsTests(new ConfigurationBuilder());

public sealed class ManagerSeveralPresetsTests() : SeveralPresetsTests(new ConfigurationManager());

/// <summary>A later version can have several presets, so the texts that could choose them are errors today.</summary>
public abstract class SeveralPresetsTests(IConfigurationBuilder builder) : PresetTestBase(builder)
{
    private const string Presets = """{"K":"x","ConfigurationExpressions:Presets":{"a":{"K":"1"},"b":{"K":"2"}}}""";
    private const string Problem = "only one preset can be chosen";

    [Theory]
    [InlineData("a,hunter2")]
    [InlineData("a, b")]
    [InlineData(",")]
    [InlineData("~{echo('a,hunter2')}")]
    public void A_comma_in_the_choice_is_an_error_that_does_not_show_it(string choice)
    {
        AddJson(Presets);
        var root = BuildWith(choice);

        foreach (var error in new[] { FailVerify(root), Fail(root, "K") })
        {
            error.Code.Should().Be("several-presets");
            error.Keys.Should().Equal("Preset");
            error.Message.Should().Contain(Problem).And.NotContain("hunter2");
        }
    }

    [Theory]
    [InlineData("""{"Preset":["hunter2","b"]}""")]
    [InlineData("""{"Preset":{"First":"hunter2"}}""")]
    public void Keys_below_the_choice_are_an_error(string choice)
    {
        AddJson(Presets);
        AddJson(choice);
        var root = Build();

        foreach (var error in new[] { FailVerify(root), Fail(root, "K") })
        {
            error.Code.Should().Be("several-presets");
            error.Keys.Should().Equal("Preset");
            error.Message.Should().Contain(Problem).And.Contain("Source: ").And.NotContain("hunter2");
        }
    }

    [Fact]
    public void Keys_below_the_choice_are_an_error_beside_a_plain_choice()
    {
        AddJson(Presets);
        AddValue("Preset:0", "b");

        Fail(BuildWith("a"), "K").Code.Should().Be("several-presets");
    }

    [Fact]
    public void Keys_below_the_choice_in_a_later_source_are_an_error_of_the_check()
    {
        AddJson(Presets);
        AddExpressions();
        AddValue("Preset:0", "a");

        FailVerify(Builder.Build()).Mistakes.Should().ContainSingle().Which.Code.Should().Be("several-presets");
    }

    [Fact]
    public void A_list_that_appears_later_is_seen_by_the_next_read()
    {
        AddJson(Presets);
        var root = BuildWith("a");
        root["K"].Should().Be("1");

        root["Preset:0"] = "b";

        Fail(root, "K").Code.Should().Be("several-presets");
    }

    [Theory]
    [InlineData("""{"Preset":[]}""")]
    [InlineData("""{"Preset":null}""")]
    [InlineData("""{"PresetOther":["a"]}""")]
    public void Nothing_below_the_choice_chooses_nothing(string choice)
    {
        AddJson(Presets);
        AddJson(choice);
        var root = Build();

        root.VerifyExpressions();
        root["K"].Should().Be("x");
    }

    [Fact]
    public void A_comma_in_the_name_of_a_preset_is_an_error_of_the_check_also_when_nobody_chooses_it()
    {
        AddJson(Presets);
        AddJson("""{"ConfigurationExpressions:Presets":{"a,b":{"K":"hunter2","L":"y"}}}""");

        var error = FailVerify(BuildWith("a"));

        error.Mistakes.Should().ContainSingle().Which.Code.Should().Be("several-presets");
        error.Keys.Should().Equal("ConfigurationExpressions:Presets:a,b");
        error.Message.Should().Contain(Problem).And.Contain("Fix: ").And.NotContain("hunter2");
    }

    [Theory]
    [InlineData(null, "the presets are off")]
    [InlineData("Preset", "the key Preset chooses the preset")]
    public void A_list_under_the_key_of_the_package_that_does_not_count_is_one_error(string? presetKey, string problem)
    {
        AddJson("""{"ConfigurationExpressions:Preset":["hunter2","b"]}""");
        var root = Builder.AddExpressions(ExpressionMode.Expand, o => _ = presetKey is null ? o : o.UsePresets(presetKey)).Build();

        var error = FailVerify(root);

        error.Mistakes.Should().ContainSingle().Which.Code.Should().Be("presets-off");
        error.Keys.Should().Equal("ConfigurationExpressions:Preset");
        error.Message.Should().Contain(problem).And.NotContain("hunter2");
    }
}
