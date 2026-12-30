using System.Text;
using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The behaviour that is the same with both builders of the framework.</summary>
public abstract class ProviderTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private int _runs;

    protected ProviderTests() => Builder = CreateBuilder();

    protected IConfigurationBuilder Builder { get; }

    protected int Runs => _runs;

    public void Dispose()
    {
        _temp.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void A_value_of_a_stream_source_is_replaced()
    {
        AddJson("""{"Db":"r-~{stand}","P":"x"}""");
        var root = AddStand().Build();

        root["Db"].Should().Be("r-f1");
        root["db"].Should().Be("r-f1");
        root["P"].Should().Be("x");
        root["Missing"].Should().BeNull();
    }

    [Fact]
    public void A_value_from_the_setter_is_replaced()
    {
        AddValue("Db", "a");
        var root = AddStand().Build();

        root["Db"] = "set-~{stand}";

        root["Db"].Should().Be("set-f1");
    }

    [Fact]
    public void The_setter_keeps_nothing_in_the_provider()
    {
        AddValue("Db", "a");
        var provider = ProviderOf(AddStand().Build());

        provider.Set("New", "1");

        provider.GetChildKeys([], null).Should().BeEmpty();
    }

    [Fact]
    public void A_later_plain_value_wins_and_the_function_never_runs()
    {
        AddValue("Db", "~{stand}");
        AddStand();
        AddValue("Db", "plain");
        var root = Builder.Build();

        root["Db"].Should().Be("plain");
        root.AsEnumerable().Should().Contain(new KeyValuePair<string, string?>("Db", "plain"));
        Runs.Should().Be(0);
    }

    [Fact]
    public void An_overridden_source_is_not_asked()
    {
        var first = new TestSource("Db", "~{stand}");
        Builder.Add(first);
        AddValue("Db", "b-~{stand}");
        var root = AddStand().Build();

        root["Db"].Should().Be("b-f1");

        first.Reads.Should().Be(0);
    }

    [Fact]
    public void A_source_is_loaded_once()
    {
        var source = new TestSource("Db", "~{stand}");
        Builder.Add(source);

        AddStand().Build()["Db"].Should().Be("f1");

        source.Loads.Should().Be(1);
    }

    [Fact]
    public void The_real_providers_stay_in_the_root()
    {
        AddJson("""{"Db":"~{stand}"}""");

        var providers = AddStand().Build().Providers.ToList();

        providers.Should().ContainSingle(provider => provider is JsonStreamConfigurationProvider);
        providers[^1].Should().BeOfType<ExpressionConfigurationProvider>();
    }

    [Fact]
    public void An_edited_file_is_replaced_again_and_a_mistake_is_never_raw_text()
    {
        var file = WriteJson("""{"Db":"a-~{stand}"}""");
        Builder.AddJsonFile(file);
        var root = AddStand().Build();
        root["Db"].Should().Be("a-f1");

        WriteJson("""{"Db":"b-~{stand}","C":"~{stnad}"}""");
        root.Reload();
        root["Db"].Should().Be("b-f1");
        var error = Fail(root, "C");
        error.Keys.Should().Equal("C");
        error.Message.Should().StartWith("C: ").And.Contain("unknown function").And
            .Contain("settings.json").And.NotContain("stnad");

        WriteJson("""{"Db":"plain"}""");
        root.Reload();
        root["Db"].Should().Be("plain");
        Runs.Should().Be(1);
    }

    [Fact]
    public void The_source_is_named_only_in_an_error()
    {
        var source = new TestSource("Db", "~{stand}~{none ?? x}");
        Builder.Add(source);
        var values = AddStand(o => o.AddFunc("none", _ => null)).Build();
        values["Db"].Should().Be("f1x");
        source.NameReads.Should().Be(0);

        values["Db"] = "~{none}";

        Fail(values, "Db").Message.Should().StartWith("Db: ~{none} has no value").And.Contain($"Source: {TestSource.Name}.");
    }

    [Fact]
    public void A_null_in_json_is_the_same_as_without_the_package()
    {
        const string json = """{"A":null,"B":"","O":{"A":null,"L":[]},"P":"x"}""";
        AddJson(json);
        var with = AddStand().Build();
        var without = CreateBuilder().AddJsonStream(ToStream(json)).Build();

        with.AsEnumerable().Should().Equal(without.AsEnumerable());
        foreach (var key in new[] { "A", "B", "O", "O:A", "O:L", "P", "Missing" })
        {
            with[key].Should().Be(without[key], key);
            with.GetSection(key).Exists().Should().Be(without.GetSection(key).Exists(), key);
        }

        with.Get<ContosoSettings>().Should().BeEquivalentTo(without.Get<ContosoSettings>());
    }

    [Fact]
    public void A_dictionary_has_only_the_keys_of_the_user()
    {
        AddJson("""{"b":"~{stand}","a":"1"}""");

        var values = AddStand().Build().Get<Dictionary<string, string>>();

        values.Should().Equal(new Dictionary<string, string> { ["a"] = "1", ["b"] = "f1" });
    }

    [Fact]
    public async Task Options_have_the_new_value_after_the_file_changed()
    {
        var cancellation = TestContext.Current.CancellationToken;
        WriteJson("""{"Contoso":{"Db":"a-~{stand}"}}""");
        using var files = new PhysicalFileProvider(_temp.Path);
        Builder.AddJsonFile(files, "settings.json", optional: false, reloadOnChange: true);
        var root = AddStand().Build();
        using var lifetime = (IDisposable)root;
        await using var services = new ServiceCollection()
            .Configure<ContosoSettings>(root.GetSection("Contoso"))
            .BuildServiceProvider();
        var monitor = services.GetRequiredService<IOptionsMonitor<ContosoSettings>>();
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = monitor.OnChange(settings =>
        {
            if (settings.Db == "b-f1")
                changed.TrySetResult();
        });
        monitor.CurrentValue.Db.Should().Be("a-f1");

        WriteJson("""{"Contoso":{"Db":"b-~{stand}"}}""");

        await changed.Task.WaitAsync(TimeSpan.FromSeconds(20), cancellation);
        monitor.CurrentValue.Db.Should().Be("b-f1");
    }

    [Fact]
    public void Two_builders_share_no_result()
    {
        var roots = new[] { "a", "b" }.Select(stand =>
        {
            var builder = CreateBuilder();
            builder.AddInMemoryCollection([new("Db", "~{stand}")]);
            return builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => stand)).Build();
        }).ToList();

        roots.Select(root => root["Db"]).Should().Equal("a", "b");
        roots.Select(root => root["Db"]).Should().Equal("a", "b");
    }

    [Fact]
    public async Task Parallel_reads_of_one_key_run_the_function_once()
    {
        const int readers = 32;
        var cancellation = TestContext.Current.CancellationToken;
        using var start = new Barrier(readers);
        AddValue("Db", "~{count}");
        var root = Add(o => o.AddFunc("count", _ =>
        {
            Thread.Sleep(50);
            return $"{Interlocked.Increment(ref _runs)}";
        })).Build();

        var reads = Enumerable.Range(0, readers).Select(_ => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait(cancellation);
                return root["Db"];
            },
            cancellation,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default));

        (await Task.WhenAll(reads)).Should().HaveCount(readers).And.AllBe("1");
        Runs.Should().Be(1);
    }

    [Fact]
    public async Task A_function_that_reads_its_own_key_is_an_error()
    {
        var cancellation = TestContext.Current.CancellationToken;
        IConfigurationRoot? root = null;
        AddValue("A", "~{own}");
        root = Add(o => o.AddFunc("own", _ => root!["A"])).Build();

        var read = () => Task.Run(() => root["A"], cancellation).WaitAsync(TimeSpan.FromSeconds(5), cancellation);

        (await read.Should().ThrowAsync<ExpressionException>()).Which.Message.Should().StartWith("A: ~{own} reads itself");
    }

    [Fact]
    public void Config_reads_another_key_and_the_key_is_known()
    {
        AddValue("Db", "~{config(Vars:Domain)}");
        AddValue("Vars:Domain", "~{stand}.~{{contoso}");
        var root = AddStand().Build();

        root["Db"].Should().Be("f1.~{contoso}");

        ProviderOf(root).Evaluator.ReferencedKeysOf(null).Should().Equal("Vars:Domain");
    }

    [Fact]
    public void Results_are_kept_after_a_reload()
    {
        AddValue("Db", "~{stand}");
        var root = AddStand().Build();
        root["Db"].Should().Be("f1");

        root.Reload();

        root["Db"].Should().Be("f1");
        Runs.Should().Be(1);
    }

    [Fact]
    public void Verify_runs_no_function_and_removes_escapes()
    {
        AddJson("""{"Db":"~{stand}","E":"a~{{b","P":"x"}""");
        Add(o => o.AddFunc("stand", _ => $"{++_runs}"), ExpressionMode.Reject);
        var root = Builder.Build();

        Fail(root, "Db").Message.Should().Contain("is not allowed").And.Contain("ExpressionMode.Expand");
        root["E"].Should().Be("a~{b");
        root["P"].Should().Be("x");
        Runs.Should().Be(0);
    }

    [Theory]
    [InlineData(ExpressionMode.Expand, "Expand")]
    [InlineData(ExpressionMode.Reject, "Reject")]
    public void The_provider_shows_its_mode(ExpressionMode mode, string expected)
    {
        var provider = ProviderOf(Add(_ => { }, mode).Build());

        provider.Mode.Should().Be(expected);
        provider.ToString().Should().Be($"DragoAnt.Configuration.Expressions ({expected})");
    }

    [Fact]
    public void The_provider_answers_only_for_text_that_changes()
    {
        AddJson("""{"Db":"~{stand}","E":"~{{","P":"x"}""");
        var provider = ProviderOf(AddStand().Build());

        provider.TryGet("Db", out _).Should().BeTrue();
        provider.TryGet("E", out _).Should().BeTrue();
        provider.TryGet("P", out _).Should().BeFalse();
        provider.TryGet("Missing", out _).Should().BeFalse();
    }

    [Fact]
    public void A_second_call_adds_functions_and_moves_the_provider_to_the_end()
    {
        AddValue("A", "~{stand}");
        AddStand();
        AddValue("B", "~{stand}-~{next}");
        Add(o => o.AddFunc("next", _ => "n"));
        var root = Builder.Build();

        root["A"].Should().Be("f1");
        root["B"].Should().Be("f1-n");
        root.Providers.Last().Should().BeOfType<ExpressionConfigurationProvider>();
        Runs.Should().Be(1);
    }

    [Fact]
    public void A_second_call_does_not_move_a_provider_that_is_last()
    {
        var source = new TestSource("Db", "~{stand}");
        Builder.Add(source);
        AddStand();
        var sources = Builder.Sources.ToList();

        Add(o => o.AddFunc("next", _ => "n"), ExpressionMode.Reject);

        Builder.Sources.Should().Equal(sources);
        var root = Builder.Build();
        source.Loads.Should().Be(1);
        ProviderOf(root).Mode.Should().Be("Reject");
        Fail(root, "Db").Message.Should().Contain("is not allowed");
    }

    [Fact]
    public void A_second_call_that_throws_changes_nothing()
    {
        AddValue("Db", "~{stand}");
        AddStand();
        AddValue("Later", "x");
        var sources = Builder.Sources.ToList();

        var add = () => Add(
            o =>
            {
                o.ContentRoot = "root";
                o.LoggerFactory = NullLoggerFactory.Instance;
                o.FunctionTimeout = TimeSpan.FromSeconds(1);
                o.UseTextFormats = o.UseEscapeFormats = false;
                o.LocalEnvironments.Clear();
                o.LocalEnvironments.Add("Local");
                o.ExpandEverywhere().AddFunc("next", _ => "n").AddFormat("f", value => value).AddFunc("stand", _ => "2");
            },
            ExpressionMode.Reject);

        add.Should().Throw<ExpressionException>().Which.Message.Should().Contain("'stand'");
        Builder.Sources.Should().Equal(sources);
        Builder.Build()["Db"].Should().Be("f1");
        var options = Builder.Sources.OfType<ExpressionConfigurationSource>().Should().ContainSingle().Which.Options;
        options.ContentRoot.Should().BeNull();
        options.LoggerFactory.Should().BeNull();
        options.FunctionTimeout.Should().Be(TimeSpan.FromSeconds(30));
        options.LocalEnvironments.Should().Equal("Development");
        options.ExpandsEverywhere.Should().BeFalse();
        (options.UseTextFormats && options.UseEscapeFormats).Should().BeTrue();
        options.Registry.TryGet("next", out _).Should().BeFalse();
        options.Registry.TryGetFormat("f", out _).Should().BeFalse();
    }

    [Fact]
    public void An_extension_of_a_call_that_throws_can_be_added_again_with_its_built_in_functions()
    {
        AddValue("Db", "~{a}-~{stand}");
        AddStand();
        var add = () => Add(o =>
        {
            o.AddExtension<ContosoExtension>();
            throw new TimeoutException();
        });
        add.Should().Throw<TimeoutException>();

        Add(o => o.AddExtension<ContosoExtension>());

        Builder.Build()["Db"].Should().Be("A-f1");
    }

    [Fact]
    public void A_first_call_that_throws_changes_nothing()
    {
        AddValue("Db", "x");
        var sources = Builder.Sources.ToList();

        var add = () => Add(_ => throw new TimeoutException());

        add.Should().Throw<TimeoutException>();
        Builder.Sources.Should().Equal(sources);
    }

    [Fact]
    public void The_arguments_are_checked()
    {
        var noBuilder = () => ExpressionConfigurationExtensions.AddExpressions(null!, ExpressionMode.Expand, _ => { });
        var noOptions = () => Builder.AddExpressions(ExpressionMode.Expand, null!);

        noBuilder.Should().Throw<ArgumentNullException>().WithParameterName("builder");
        noOptions.Should().Throw<ArgumentNullException>().WithParameterName("configure");
    }

    protected abstract IConfigurationBuilder CreateBuilder();

    protected static ExpressionException Fail(IConfiguration configuration, string key)
    {
        var read = () => configuration[key];
        return read.Should().Throw<ExpressionException>().Which;
    }

    protected void AddValue(string key, string value) => Builder.AddInMemoryCollection([new(key, value)]);

    protected void AddJson(string json) => Builder.AddJsonStream(ToStream(json));

    protected IConfigurationBuilder AddStand(Action<ExpressionOptions>? more = null) => Add(o =>
    {
        o.AddFunc("stand", _ => $"f{++_runs}");
        more?.Invoke(o);
    });

    protected IConfigurationBuilder Add(
        Action<ExpressionOptions> configure,
        ExpressionMode mode = ExpressionMode.Expand) => Builder.AddExpressions(mode, configure);

    private static MemoryStream ToStream(string json) => new(Encoding.UTF8.GetBytes(json));

    private static ExpressionConfigurationProvider ProviderOf(IConfigurationRoot root) =>
        root.Providers.OfType<ExpressionConfigurationProvider>().Should().ContainSingle().Which;

    // The file is moved into place, so a watcher never sees half of it.
    private string WriteJson(string json)
    {
        var file = Path.Combine(_temp.Path, "settings.json");
        File.WriteAllText($"{file}.new", json);
        File.Move($"{file}.new", file, overwrite: true);
        return file;
    }

    private sealed class ContosoSettings
    {
        public string? A { get; set; } = "default";

        public string? B { get; set; } = "default";

        public string? Db { get; set; } = "default";
    }
}
