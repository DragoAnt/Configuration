using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Presets;

public sealed class BuilderPresetTests() : PresetTests(new ConfigurationBuilder());

public sealed class ManagerPresetTests() : PresetTests(new ConfigurationManager())
{
    [Fact]
    public void A_later_source_can_choose_the_preset()
    {
        AddJson(Example);
        var root = BuildWith("stage");

        AddValue("Preset", "feature");

        root["Orders"].Should().Be("https://orders-f1.contoso.example");
        root.VerifyExpressions();
    }

    [Fact]
    public void A_second_call_reads_the_presets_that_were_added_before_it()
    {
        AddJson("""{"A":"a","B":"b","C":"c"}""");
        AddExpressions();
        AddJson("""{"B":"b2","Presets":{"stage":{"A":"stage-~{preset}"}}}""");
        AddValue("Preset", "stage");

        var root = Builder.AddExpressions(ExpressionMode.Expand, _ => { }).Build();

        new[] { "A", "B", "C", "Missing" }.Select(key => root[key]).Should().Equal("stage-stage", "b2", "c", null);
        root.VerifyExpressions();
    }
}

/// <summary>The values that a chosen preset gives, the same with both builders of the framework.</summary>
public abstract class PresetTests(IConfigurationBuilder builder) : PresetTestBase(builder)
{
    protected const string Example = """
        {
          "Vars": { "Suffix": ".dev.contoso.example" },
          "Orders": "https://orders~{config(Vars:Suffix)}",
          "Presets": {
            "stage":   { "Vars": { "Suffix": ".stage.contoso.example" } },
            "feature": { "Vars": { "Suffix": "-~{stand}.contoso.example" } }
          }
        }
        """;

    [Theory]
    [InlineData(null, ".dev.contoso.example")]
    [InlineData("", ".dev.contoso.example")]
    [InlineData("stage", ".stage.contoso.example")]
    [InlineData("STAGE", ".stage.contoso.example")]
    [InlineData("feature", "-f1.contoso.example")]
    public void The_key_chooses_the_preset(string? preset, string suffix)
    {
        AddJson(Example);
        var root = BuildWith(preset);

        root["Vars:Suffix"].Should().Be(suffix);
        root["Orders"].Should().Be($"https://orders{suffix}");
        root.VerifyExpressions();
    }

    [Theory]
    [InlineData("K=1 P=2", "2")]
    [InlineData("P=2 K=1", "1")]
    [InlineData("K=1 P=2 K=3", "3")]
    [InlineData("K=1 P=2 P=3", "3")]
    [InlineData("P=2 K=1 P=3", "3")]
    [InlineData("P=2 K=1 P=3 K=4", "4")]
    public void A_preset_has_the_place_of_its_source(string sources, string expected)
    {
        foreach (var source in sources.Split(' '))
            AddValue(source[0] == 'P' ? "Presets:stage:Key" : "Key", source[2..]);
        AddValue("Copy", "~{config(Key)}");

        var root = BuildWith("stage");

        root["Key"].Should().Be(expected);
        root["Copy"].Should().Be(expected);
    }

    [Fact]
    public void In_one_source_the_preset_wins()
    {
        AddJson("""{"Presets":{"stage":{"Key":"preset"}},"Key":"plain"}""");

        BuildWith("stage")["Key"].Should().Be("preset");
    }

    [Fact]
    public void A_later_file_changes_and_adds_presets()
    {
        AddJson("""{"A":"a","B":"b","Presets":{"stage":{"A":"stage a","B":"stage b"}}}""");
        AddJson("""{"Presets":{"stage":{"B":"my b"},"mine":{"A":"mine"}}}""");
        AddValue("Preset", "stage");
        var root = Build();

        root["A"].Should().Be("stage a");
        root["B"].Should().Be("my b");

        root["Preset"] = "mine";
        root["A"].Should().Be("mine");
        root["B"].Should().Be("b");
    }

    [Fact]
    public void Sections_children_and_binding_see_the_preset()
    {
        AddJson("""
            {
              "Mail": { "Host": "localhost", "Port": 25 },
              "Presets": { "stage": { "Mail": { "Host": "mail-~{stand}", "User": "robin" }, "Only": { "A": "1" } } }
            }
            """);
        var root = BuildWith("stage");

        root.GetSection("Mail").GetChildren().Select(child => (child.Key, child.Value))
            .Should().Equal(("Host", "mail-f1"), ("Port", "25"), ("User", "robin"));
        root.GetSection("Mail").Get<MailSettings>().Should().Be(new MailSettings { Host = "mail-f1", Port = 25, User = "robin" });
        root.GetChildren().Select(child => child.Key).Should().Equal("Mail", "Only", "Preset", "Presets");
        root.GetSection("Only").Exists().Should().BeTrue();
        root.GetSection("Only").Get<Dictionary<string, string>>().Should().Equal(new Dictionary<string, string> { ["A"] = "1" });
    }

    [Fact]
    public void Without_a_chosen_preset_its_keys_do_not_appear()
    {
        AddJson("""{"A":"a","Presets":{"stage":{"Only":"x"}}}""");
        var root = BuildWith("");

        root.GetChildren().Select(child => child.Key).Should().Equal("A", "Preset", "Presets");
        root["Only"].Should().BeNull();
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    public void An_empty_value_of_a_preset_replaces_the_value_below(string value)
    {
        AddJson($$"""{"A":"a","Presets":{"stage":{"A":{{value}} } } }""");
        var root = BuildWith("stage");

        root["A"].Should().BeNullOrEmpty();
        root.VerifyExpressions();
    }

    [Fact]
    public void A_reload_reads_the_new_choice_and_the_new_preset()
    {
        Builder.AddJsonFile(WriteJson("""{"Preset":"a","K":"x","Presets":{"a":{"K":"a1"},"b":{"K":"b1"}}}"""));
        var root = Build();
        root["K"].Should().Be("a1");

        WriteJson("""{"Preset":"b","K":"x","Presets":{"a":{"K":"a1"},"b":{"K":"b2"}}}""");
        root.Reload();
        root["K"].Should().Be("b2");

        WriteJson("""{"Preset":"b","K":"x","Presets":{"a":{"K":"a1"}}}""");
        root.Reload();
        Fail(root, "K").Message.Should().EndWith("#unknown-preset");

        WriteJson("""{"K":"x","Presets":{"a":{"K":"a1"}}}""");
        root.Reload();
        root["K"].Should().Be("x");
    }

    [Fact]
    public void A_preset_that_is_set_in_code_is_known()
    {
        AddJson("""{"K":"x","Presets":{"a":{"K":"a1"}}}""");
        var root = BuildWith("a");
        root["K"].Should().Be("a1");

        root["Presets:b:K"] = "b1";
        root["Preset"] = "b";

        root["K"].Should().Be("b1");
    }

    [Fact]
    public void Other_presets_are_never_replaced_checked_or_run()
    {
        AddJson("""{"K":"x","Presets":{"stage":{"K":"s"},"broken":{"K":"~{","L":"~{unknown}","M":"~{stand}"}}}""");
        var root = BuildWith("stage");

        root.VerifyExpressions();

        root["K"].Should().Be("s");
        Runs.Should().Be(0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("stage")]
    [InlineData("other")]
    public void The_section_of_the_presets_gives_the_raw_text(string preset)
    {
        AddJson("""{"Presets":{"stage":{"K":"~{stand}~{{x"},"other":{"K":"~{unknown}"}}}""");
        AddValue("Unused", "x");
        AddValue("Preset", preset);
        var root = Build();

        root["Presets:stage:K"].Should().Be("~{stand}~{{x");
        root.GetSection("presets").GetSection("other")["K"].Should().Be("~{unknown}");
        Runs.Should().Be(0);
    }

    [Theory]
    [InlineData("STAGE", "stage")]
    [InlineData("", "none")]
    public void The_function_preset_gives_the_name_as_it_is_declared(string preset, string expected)
    {
        AddJson("""{"A":"~{preset ?? none}","B":"~{preset() ?? none}","Presets":{"stage":{"C":"in ~{preset}"}}}""");
        var root = BuildWith(preset);

        root["A"].Should().Be(expected);
        root["B"].Should().Be(expected);
        root["C"].Should().Be(preset.Length > 0 ? "in stage" : null);
    }

    [Fact]
    public void The_function_preset_without_a_chosen_one_has_no_value()
    {
        AddJson("""{"A":"~{preset}","Presets":{"stage":{}}}""");

        Fail(BuildWith(null), "A").Message.Should().StartWith("A: ~{preset} has no value");
    }

    [Fact]
    public void Plain_presets_work_where_expressions_are_not_replaced()
    {
        AddJson("""{"A":"a","B":"b","Presets":{"stage":{"A":"stage","B":"~{stand}"}}}""");
        var root = BuildWith("stage", ExpressionMode.Verify);

        root["A"].Should().Be("stage");
        FailVerify(root).Message.Should().StartWith("B: ~{stand} is not allowed").And.EndWith("#not-local");
        Runs.Should().Be(0);
    }

    [Fact]
    public void An_expression_can_choose_the_preset()
    {
        AddJson("""{"K":"x","Default":"sta","Presets":{"stage":{"K":"s"}}}""");
        AddValue("Preset", "~{config(Default)}~{echo(ge)}");
        var root = Build();

        root["K"].Should().Be("s");
        root["Preset"].Should().Be("stage");
        root.VerifyExpressions();
    }

    [Fact]
    public void Without_UsePresets_nothing_changes()
    {
        var source = new TestSource("K", "x");
        Builder.Add(source);
        AddJson("""{"Preset":"stage","Presets":{"stage":{"K":"s","L":"~{stand}"}}}""");
        var root = Builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "f1")).Build();

        root["K"].Should().Be("x");
        source.Reads.Should().Be(2, "the root and the expressions each ask once");
        root["L"].Should().BeNull();
        root["Presets:stage:L"].Should().Be("f1");
        root["K"] = "~{preset}";
        Fail(root, "K").Message.Should().EndWith("#unknown-function");
    }

    [Fact]
    public async Task One_read_never_mixes_two_presets()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var choice = new SwitchSource("a");
        AddJson("""
            {
              "X": "base",
              "All": "~{preset} ~{config(X)} ~{config(Y)} ~{config(X)}",
              "Y": "~{config(X)}",
              "Presets": { "a": { "X": "a" }, "b": { "X": "b" } }
            }
            """);
        Builder.Add(choice);
        var root = Build();
        using var start = new Barrier(2);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);

        var write = Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait(cancellation);
                for (var index = 0; !stop.IsCancellationRequested; index++)
                    choice.Switch(index % 2 == 0 ? "b" : "a");
            },
            cancellation,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        start.SignalAndWait(cancellation);
        var seen = new HashSet<string?>();
        try
        {
            for (var index = 0; index < 5_000; index++)
                seen.Add(root["All"]);
        }
        finally
        {
            await stop.CancelAsync();
            await write;
        }

        seen.Should().BeEquivalentTo("a a a a", "b b b b");
    }

    private sealed record MailSettings
    {
        public string? Host { get; init; }

        public int Port { get; init; }

        public string? User { get; init; }
    }

    private sealed class SwitchSource(string first) : IConfigurationSource
    {
        private Provider? _provider;

        public IConfigurationProvider Build(IConfigurationBuilder builder) => _provider = new(first);

        public void Switch(string name) => _provider!.Switch(name);

        private sealed class Provider(string first) : ConfigurationProvider
        {
            public override void Load() => Switch(first);

            public void Switch(string name)
            {
                Data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["Preset"] = name };
                OnReload();
            }
        }
    }
}
