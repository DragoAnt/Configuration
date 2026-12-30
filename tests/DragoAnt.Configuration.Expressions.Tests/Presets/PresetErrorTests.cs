using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Presets;

public sealed class BuilderPresetErrorTests() : PresetErrorTests(new ConfigurationBuilder())
{
    [Fact]
    public void A_later_source_that_chooses_another_preset_is_an_error()
    {
        AddJson("""{"K":"x","Presets":{"a":{"K":"1"},"b":{"K":"2"}}}""");
        AddValue("Preset", "a");
        AddExpressions();
        AddValue("Preset", "b");

        var error = FailVerify(Builder.Build());

        error.Keys.Should().Equal("Preset");
        error.Message.Should().StartWith("Preset: ").And.Contain("chooses the preset").And.EndWith("#later-override");
    }

    [Fact]
    public void A_later_value_of_a_key_that_the_choice_reads_is_an_error()
    {
        AddJson("""{"K":"x","Default":"a","Preset":"~{config(Default)}","Presets":{"a":{"K":"1"},"b":{"K":"2"}}}""");
        AddExpressions();
        AddValue("Default", "b");

        FailVerify(Builder.Build()).Keys.Should().Equal("Default");
    }
}

public sealed class ManagerPresetErrorTests() : PresetErrorTests(new ConfigurationManager());

/// <summary>The mistakes with presets, the same with both builders of the framework.</summary>
public abstract class PresetErrorTests(IConfigurationBuilder builder) : PresetTestBase(builder)
{
    [Fact]
    public void An_unknown_name_is_one_error_that_lists_the_names()
    {
        Builder.AddJsonFile(WriteJson("""{"A":"a","B":"b","Preset":"stgae","Presets":{"stage":{},"feature":{"A":"f"}}}"""));
        AddJson("""{"Presets":{"mine":{"A":"m"}}}""");
        var root = Build();

        foreach (var error in new[] { FailVerify(root), Fail(root, "A"), Fail(root, "Missing"), Fail(() => root.GetChildren().ToList()) })
        {
            error.Keys.Should().Equal("Preset");
            error.Message.Should().StartWith("Preset: ").And.Contain("'stgae'").And.Contain("feature, mine, stage").And
                .Contain("appsettings.json").And.EndWith("#unknown-preset").And.NotContain(Environment.NewLine);
        }

        root["Preset"].Should().Be("stgae");
        root.GetSection("Presets").GetChildren().Should().HaveCount(3);
    }

    [Theory]
    [InlineData("stage:Vars")]
    [InlineData(" ")]
    [InlineData("stage ")]
    public void A_text_that_is_not_a_name_is_unknown(string preset)
    {
        AddJson("""{"A":"a","Presets":{"stage":{"Vars":{"A":"x"}}}}""");

        Fail(BuildWith(preset), "A").Message.Should().EndWith("#unknown-preset");
    }

    [Fact]
    public void An_unknown_name_that_an_expression_gave_is_not_shown()
    {
        AddJson("""{"A":"a","Preset":"~{stand}","Presets":{"stage":{}}}""");

        Fail(Build(), "A").Message.Should().Contain("stage").And.EndWith("#unknown-preset").And.NotContain("f1");
    }

    [Fact]
    public void An_error_names_the_real_key_and_the_source_with_the_preset()
    {
        Builder.AddJsonFile(WriteJson("""{"Vars":{"A":"a"},"B":"~{none}","Presets":{"stage":{"Vars":{"A":"~{none}"}}}}"""));

        var error = FailVerify(BuildWith("stage"));

        error.Keys.Should().Equal("B", "Vars:A");
        var lines = error.Message.Split(Environment.NewLine);
        lines[0].Should().Contain("appsettings.json").And.NotContain("preset 'stage'");
        lines[1].Should().StartWith("Vars:A: ~{none} has no value").And.MatchRegex("Source: .*appsettings.json.*, preset 'stage'\\.");
    }

    [Theory]
    [InlineData("""{"L":["x"]}""", """{"L":["a","b","c"]}""", true)]
    [InlineData("""{"L":[]}""", """{"L":["a"]}""", true)]
    [InlineData("""{"S":{"L":[{"A":"x"}]}}""", """{"S":{"L":[{"A":"a"},{"A":"b"}]}}""", true)]
    [InlineData("""{"S":null}""", """{"S":{"A":"a"}}""", true)]
    [InlineData("""{"L":["x","y","z"]}""", """{"L":["a","b","c"]}""", false)]
    [InlineData("""{"L":["x","y"]}""", """{"L":["a"]}""", false)]
    [InlineData("""{"L":["x"]}""", """{"M":["a","b"]}""", false)]
    [InlineData("""{"S":{"404":"x"}}""", """{"S":{"404":"a","500":"b"}}""", false)]
    [InlineData("""{"S":{"A":"x"}}""", """{"S":{"A":"a","B":"b"}}""", false)]
    [InlineData("""{"S":null}""", """{"S":"a"}""", false)]
    public void A_preset_cannot_leave_a_rest_of_a_list_or_a_section(string preset, string below, bool isError)
    {
        AddJson(below);
        Builder.AddJsonFile(WriteJson($$"""{"Presets":{"stage":{{preset}},"other":{"L":["o"],"S":null} } }"""));
        var root = BuildWith("stage");

        if (!isError)
        {
            root.VerifyExpressions();
            return;
        }

        var error = FailVerify(root);
        error.Keys.Should().ContainSingle().Which.Should().BeOneOf("L", "S", "S:L");
        error.Message.Should().MatchRegex("Source: .*appsettings.json.*, preset 'stage'\\.").And.EndWith("#preset-list").And
            .NotContain(Environment.NewLine);
        Fail(() => root.GetSection(error.Keys[0]).Get<string[]>()).Message.Should().Be(error.Message);
    }

    [Fact]
    public void A_list_is_compared_with_the_plain_values_of_its_source_and_with_the_preset_below()
    {
        AddJson("""{"L":["a","b"],"Presets":{"stage":{"L":["x"],"M":["1","2"]}}}""");
        AddJson("""{"Presets":{"stage":{"M":["3"]}}}""");

        FailVerify(BuildWith("stage")).Keys.Should().Equal("L", "M");
    }

    [Fact]
    public void A_later_list_over_the_list_of_a_preset_is_no_error()
    {
        AddJson("""{"L":["a"],"Presets":{"stage":{"L":["x","y"]}}}""");
        AddValue("L:0", "z");
        var root = BuildWith("stage");

        root.VerifyExpressions();
        root.GetSection("L").Get<string[]>().Should().Equal("z", "y");
    }

    [Theory]
    [InlineData("""{"Preset":"~{preset ?? stage}","Presets":{"stage":{"K":"s"}}}""")]
    [InlineData("""{"Preset":"~{config(Default)}","Default":"~{preset}","Presets":{"stage":{"K":"s"}}}""")]
    [InlineData("""{"Preset":"~{config(Default)}","Default":"stage","Presets":{"stage":{"Default":"other"},"other":{}}}""")]
    [InlineData("""{"Preset":"stage","Presets":{"stage":{"Preset":"other"},"other":{}}}""")]
    public void A_choice_that_reads_the_preset_is_an_error(string json)
    {
        Builder.AddJsonFile(WriteJson(json));
        AddValue("K", "x");

        var error = FailVerify(Build());

        error.Keys.Should().Equal("Preset");
        error.Message.Should().StartWith("Preset: ").And.Contain("chooses the preset").And
            .Contain("appsettings.json").And.EndWith("#preset-key");
    }

    [Fact]
    public void A_choice_that_reads_its_own_key_is_a_cycle()
    {
        AddJson("""{"K":"x","Preset":"~{config(Preset)}","Presets":{"stage":{}}}""");

        Fail(Build(), "K").Message.Should().Contain("cycle: Preset -> Preset");
    }

    [Fact]
    public async Task A_function_that_chooses_the_preset_and_reads_a_key_is_an_error()
    {
        var cancellation = TestContext.Current.CancellationToken;
        IConfigurationRoot? root = null;
        AddJson("""{"K":"x","Preset":"~{own}","Presets":{"stage":{}}}""");
        root = Builder.AddExpressions(ExpressionMode.Expand, o => o.UsePresets("Preset").AddFunc("own", _ => root!["K"])).Build();

        var read = () => Task.Run(() => root["K"], cancellation).WaitAsync(TimeSpan.FromSeconds(5), cancellation);

        (await read.Should().ThrowAsync<ExpressionException>()).Which.Message.Should().StartWith("Preset: ~{own} reads itself");
    }

    [Fact]
    public void Config_does_not_copy_an_expression_out_of_the_presets()
    {
        AddJson("""{"A":"~{config(Presets:other:K)}","B":"~{config(Presets:other:P)}","Presets":{"stage":{},"other":{"K":"~{stand}","P":"p"}}}""");
        var root = BuildWith("stage");

        root["B"].Should().Be("p");
        Fail(root, "A").Message.Should().StartWith("Presets:other:K: ").And.EndWith("#preset-text");
        Runs.Should().Be(0);
    }

    [Fact]
    public void A_chosen_preset_in_a_later_source_is_an_error()
    {
        AddJson("""{"K":"x","Presets":{"stage":{"K":"s"},"other":{}}}""");
        AddValue("Preset", "stage");
        AddExpressions();
        AddValue("Presets:other:K", "o");
        AddValue("Presets:stage:K", "late");
        var root = Builder.Build();

        root["K"].Should().Be("s");
        var error = FailVerify(root);
        error.Keys.Should().Equal("Presets:stage");
        error.Message.Should().Contain("Source: MemoryConfigurationProvider").And.EndWith("#later-source");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Presets")]
    [InlineData("presets:Default")]
    public void A_key_that_cannot_choose_is_an_error(string key)
    {
        var use = () => new ExpressionOptions().UsePresets(key);

        use.Should().Throw<ArgumentException>().Which.Message.Should().Contain("Fix: ").And.EndWith("#preset-key");
    }

    [Fact]
    public void The_key_is_required()
    {
        var use = () => new ExpressionOptions().UsePresets(null!);

        use.Should().Throw<ArgumentNullException>().WithParameterName("key");
    }

    [Fact]
    public void A_second_call_that_throws_keeps_the_key()
    {
        AddJson("""{"K":"x","Presets":{"stage":{"K":"s"}}}""");
        AddValue("Preset", "stage");
        AddExpressions();

        var add = () => Builder.AddExpressions(ExpressionMode.Expand, o =>
        {
            o.UsePresets("Other");
            throw new TimeoutException();
        });

        add.Should().Throw<TimeoutException>();
        Builder.Build()["K"].Should().Be("s");
    }
}
