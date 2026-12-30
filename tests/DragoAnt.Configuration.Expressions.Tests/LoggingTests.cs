using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class LoggingTests : IDisposable
{
    private const string Secret = "hunter2";

    private readonly EvaluatorHost _host = new();
    private readonly RecordingLoggerProvider _log = new();
    private readonly ILoggerFactory _factory;

    public LoggingTests()
    {
        _factory = _log.CreateFactory();
        _host.Options.LoggerFactory = _factory;
    }

    private IEnumerable<string> Texts => _log.Entries.Select(entry => entry.Text);

    public void Dispose() => _factory.Dispose();

    [Fact]
    public void A_replaced_expression_is_shown_with_its_source_and_time()
    {
        _host.Options.AddFunc("stand", (_, _) =>
        {
            // 12.9 ms; .NET Framework rounds in FromMilliseconds.
            _host.Time.Advance(TimeSpan.FromTicks(129_000));
            return Secret;
        });

        _host.Evaluate("a ~{stand('x') ?? y}", "Db");
        _host.Evaluate("~{stand(x)}", "Kept");

        _log.Entries.Should().Equal(
            Replaced("Db: replaced ~{stand(***) ?? ***} in 12 ms. Source: test.json"),
            Replaced("Kept: replaced ~{stand(x)}. Source: test.json"));
    }

    [Fact]
    public void A_fallback_after_a_failure_is_a_warning_with_the_reason()
    {
        _host.Options.AddFunc("fail", _ => throw new InvalidDataException(Secret)).AddFallback("fail", _ => Secret);
        _host.Options.AddExtension<ContosoExtension>(x =>
        {
            x.FallbackOnFailure = true;
            x.FunctionTimeout = TimeSpan.FromMilliseconds(50);
            x.AddFunc("author", ctx => throw ctx.Fail("the contoso store is locked.", Secret));
            x.AddFunc("slow", ctx =>
            {
                ctx.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
                throw new OperationCanceledException();
            });
            x.AddFunc("next", _ => "");
        });

        _host.Evaluate("~{fail}", "A");
        _host.Evaluate("~{fail ?? x}", "B");
        _host.Evaluate("~{author ?? x}", "C");
        _host.Evaluate("~{slow ?? x}", "D");
        _host.Evaluate("~{next ?? x}", "E");

        const string end = "The value stays until the application ends.";
        const string text = "uses its fallback in the text (??), because the function";
        _log.Entries.Should().OnlyContain(entry => entry.Level == LogLevel.Warning && entry.Id == 3);
        Texts.Should().Equal(
            $"A: ~{{fail}} uses its fallback in code, because the function failed with InvalidDataException. {end}",
            $"B: ~{{fail ?? ***}} uses its fallback in code, because the function failed with InvalidDataException. {end}",
            $"C: ~{{author ?? ***}} {text} failed: the contoso store is locked. {end}",
            $"D: ~{{slow ?? ***}} {text} took longer than 0.05 s. {end}",
            $"E: ~{{next ?? ***}} {text} was skipped after a timeout of its extension. {end}");
    }

    [Fact]
    public void A_fallback_without_a_failure_is_no_warning()
    {
        _host.Options.AddFunc("none", _ => null).AddFunc("code", _ => null).AddFallback("code", _ => Secret);

        _host.Evaluate("~{none ?? hunter2}~{code}");

        _log.Entries.Should().Equal(
            Replaced("Main: replaced ~{none ?? ***} in 0 ms. Source: test.json"),
            Replaced("Main: replaced ~{code} in 0 ms. Source: test.json"));
    }

    [Fact]
    public void No_entry_has_a_secret()
    {
        _host.Options
            .AddFunc("value", _ => Secret)
            .AddFunc("echo", (_, text) => text)
            .AddFunc("fail", _ => throw new InvalidDataException(Secret)).AddFallback("fail", _ => Secret)
            .AddFunc("none", _ => null)
            .AddFunc("author", ctx => throw ctx.Fail("it is locked", Secret)).AddFallback("author", _ => Secret)
            .AddExtension<OpenExtension>(x =>
            {
                x.FallbackOnFailure = true;
                x.AddFunc("open-none", _ => null).AddFallback("open-none", _ => Secret)
                    .AddFunc("open-fail", _ => throw new InvalidDataException(Secret))
                    .AddFunc("open-echo", (_, text) => text);
            });
        _host.Values["Other"] = Secret;
        string[] texts =
        [
            "~{value}", "~{echo('hunter2')}", "~{echo(~{value}) | conn}", "~{fail}", "~{none ?? hunter2}", "~{author}",
            "~{config(Other)}", "~{open-none}", "~{open-fail ?? hunter2}", "~{open-echo(~{value})}", "~{open-echo('hunter2')}",
            "~{open-echo(~{none ?? hunter2})}",
        ];

        for (var index = 0; index < texts.Length; index++)
            _host.Evaluate(texts[index], $"Key{index}").Should().Be(Secret);

        _log.Entries.Should().HaveCount(texts.Length + 3, "three arguments have an expression");
        Texts.Should().NotContain(text => text.Contains(Secret));
    }

    [Fact]
    public void An_extension_with_public_results_shows_them()
    {
        _host.Options.AddExtension<OpenExtension>(x => x.AddFunc("on", (_, name) => $"{name}-abc-50"));

        _host.Evaluate("~{branch}", "A");
        _host.Evaluate("~{on(feature) | json}", "B");

        Texts.Should().Equal(
            "A: replaced ~{branch} = feature-abc-50 in 0 ms. Source: test.json",
            "B: replaced ~{on(feature) | json} = feature-abc-50 in 0 ms. Source: test.json");
    }

    [Theory]
    [InlineData("~{secret}", false)]
    [InlineData("~{config(Other)}", false)]
    [InlineData("feature/abc-50", true)]
    public void A_public_result_that_a_setting_with_an_expression_gave_is_not_shown(string branch, bool isShown)
    {
        var root = new ConfigurationBuilder()
            .AddInMemoryCollection([
                new("ConfigurationExpressions:GitBranch", branch), new("Other", "~{secret}"),
                new("Db", "~{branch}"), new("Copy", "~{branch | upper}")])
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.LoggerFactory = _factory;
                o.AddFunc("secret", _ => Secret).AddExtension<GitExtension>();
            })
            .Build();

        root["Db"].Should().Be(isShown ? branch : Secret);
        root["Copy"].Should().NotBeNull();

        Texts.Should().NotContain(text => text.Contains(Secret));
        Texts.Count(text => text.Contains($" = {branch}")).Should().Be(isShown ? 2 : 0, "the kept result has the same rule");
    }

    [Fact]
    public void An_expression_is_logged_once_for_each_key()
    {
        _host.Options.AddFunc("stand", _ => "").AddFunc("next", _ => "");

        for (var index = 0; index < 100; index++)
            _host.Evaluate("~{stand}~{stand}~{next}", index % 2 == 0 ? "Db" : "DB");
        _host.Evaluate("~{stand}", "Other");

        Texts.Select(text => text[..text.IndexOf('}')]).Should().Equal(
            "Db: replaced ~{stand", "Db: replaced ~{next", "Other: replaced ~{stand");
    }

    [Fact]
    public void Config_is_logged_without_a_result_and_the_other_key_too()
    {
        _host.Options.AddFunc("stand", _ => "");
        _host.Values["Domain"] = "~{stand}";

        _host.Evaluate("~{config(Domain)}", "Db");

        Texts.Should().Equal(
            "Domain: replaced ~{stand} in 0 ms. Source: test.json",
            "Db: replaced ~{config(Domain)}. Source: test.json");
    }

    [Fact]
    public void An_error_is_not_logged()
    {
        _host.Options
            .AddFunc("fail", _ => throw new InvalidDataException())
            .AddFunc("stand", _ => "")
            .AddFormat("broken", _ => throw new InvalidDataException());

        _host.Fail("~{fail}");
        _host.Fail("~{stand | broken}");

        _log.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Entries_wait_for_the_log_and_at_most_ten_thousand_are_kept()
    {
        const int limit = 10_000;
        _host.Options.LoggerFactory = null;
        _host.Options.AddFunc("stand", _ => "");
        for (var index = 0; index < limit + 5; index++)
            _host.Evaluate("~{stand}", $"Key{index}");

        _host.Options.LoggerFactory = _factory;
        _host.Evaluate("~{stand}", "Key0");
        _host.Evaluate("~{stand}", "Late");

        var entries = _log.Entries;
        entries.Should().HaveCount(limit + 1);
        entries.Take(limit).Select(entry => entry.Text[..entry.Text.IndexOf(':')])
            .Should().Equal(Enumerable.Range(0, limit).Select(index => $"Key{index}"));
        entries[^1].Should().Be(new LogEntry(
            RecordingLoggerProvider.ExpressionsCategory,
            LogLevel.Warning,
            4,
            "This log has too many replaced expressions: further entries are not written."));
    }

    [Fact]
    public void A_fallback_warning_is_written_after_the_limit_of_the_other_entries()
    {
        const int limit = 10_000;
        AddStandAndFail();
        for (var index = 0; index <= limit; index++)
            _host.Evaluate("~{stand}", $"Key{index}");

        _host.Evaluate("~{fail}", "Db");

        _log.Entries.Skip(limit).Select(entry => entry.Id).Should().Equal(4, 3);
        Texts.Last().Should().StartWith("Db: ~{fail} uses its fallback in code");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void At_most_a_thousand_fallback_warnings_are_written_and_other_entries_go_on(bool waits)
    {
        const int limit = 1_000;
        AddStandAndFail();
        _host.Options.LoggerFactory = waits ? null : _factory;
        for (var index = 0; index < limit + 5; index++)
            _host.Evaluate("~{fail}", $"Key{index}");

        _host.Options.LoggerFactory = _factory;
        _host.Evaluate("~{fail}", "Key0");
        _host.Evaluate("~{stand}", "Db");

        var entries = _log.Entries;
        entries.Take(limit).Should().OnlyContain(entry => entry.Id == 3);
        entries.Skip(limit).Select(entry => entry.Id).Should().Equal(4, 1);
        entries[limit].Level.Should().Be(LogLevel.Warning);
        entries[limit].Text.Should().Be(
            "This log has too many fallback warnings: further entries are not written.");
    }

    [Fact]
    public void A_logger_that_throws_does_not_break_a_read()
    {
        _log.OnEntry = _ => throw new InvalidOperationException();
        _host.Options.AddFunc("stand", _ => "abc-50");

        _host.Evaluate("~{stand}", "A").Should().Be("abc-50");
        _host.Evaluate("~{stand}", "B").Should().Be("abc-50");

        _log.Entries.Should().HaveCount(2);
    }

    [Fact]
    public void A_logger_factory_that_throws_does_not_break_a_read()
    {
        _host.Options.AddFunc("stand", _ => "abc-50");
        _factory.Dispose();

        _host.Evaluate("~{stand}").Should().Be("abc-50");
    }

    [Fact]
    public void A_logger_can_read_the_configuration_on_another_thread_and_wait_for_it()
    {
        var cancellation = TestContext.Current.CancellationToken;
        List<bool> ended = [];
        _host.Options.AddFunc("stand", _ => "abc-50");
        _host.Values["Level"] = "~{stand}";
        _log.OnEntry = _ => ended.Add(Task.Factory.StartNew(
            () => _host.EvaluateKey("Level"),
            cancellation,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Wait(TimeSpan.FromSeconds(5), cancellation));

        _host.Evaluate("~{stand}", "Db");

        ended.Should().Equal(true, true);
        Texts.Select(KeyOf).Should().Equal("Db", "Level");
    }

    [Fact]
    public void The_logger_runs_after_the_outermost_value_of_the_thread()
    {
        List<string> steps = [];
        var inner = new EvaluatorHost();
        inner.Options.LoggerFactory = _factory;
        inner.Options.AddFunc("stand", _ => "");
        _host.Options
            .AddFunc("outer", _ =>
            {
                inner.Evaluate("~{stand}", "Inner");
                steps.Add("outer ends");
                return "";
            })
            .AddFunc("last", _ =>
            {
                steps.Add("last ends");
                return "";
            });
        _host.Values["Other"] = "~{last}";
        _log.OnEntry = text => steps.Add(KeyOf(text));

        _host.Evaluate("~{outer}~{config(Other)}~{last}", "Db");

        steps.Should().Equal("outer ends", "last ends", "Inner", "Db", "Other", "Db", "Db");
    }

    [Fact]
    public void The_logger_runs_after_a_value_that_throws()
    {
        List<string> steps = [];
        _host.Options.AddFunc("stand", _ => "").AddFunc("fail", _ =>
        {
            steps.Add("fail ends");
            throw new InvalidDataException();
        });
        _log.OnEntry = text => steps.Add(KeyOf(text));

        _host.Fail("~{stand}~{fail}", "Db");

        steps.Should().Equal("fail ends", "Db");
    }

    [Fact]
    public void A_computed_key_is_not_shown()
    {
        AddStandAndFail();
        _host.Options.AddFunc("secret", _ => Secret).AddFunc("next", _ => "hunter3")
            .AddFunc("locked", (_, _) => throw new TimeoutException()).AddFallback("locked", (_, _) => "");
        _host.Values[Secret] = "~{stand}~{config(~{next})}";
        _host.Values["hunter3"] = "~{fail}~{locked('hunter4')}~{config(Written)}";
        _host.Values["Written"] = "~{stand}";

        _host.Evaluate("~{config(~{secret})}", "Db");

        const string end = "The value stays until the application ends.";
        Texts.Should().Equal(
            "Db: replaced ~{secret} in 0 ms. Source: test.json",
            $"Db: ~{{fail}} uses its fallback in code, because the function failed with InvalidDataException. {end}",
            $"Db: ~{{locked(***)}} uses its fallback in code, because the function failed with TimeoutException. {end}",
            "Written: replaced ~{stand}. Source: test.json",
            "Db: replaced ~{config(~{secret})}. Source: test.json");
    }

    [Fact]
    public void A_logger_provider_that_reads_a_wrong_expression_does_not_hide_the_other_errors()
    {
        var builder = CreateBuilder(("A", "~{none}"), ("B", "~{none}"));
        builder.AddConfigurationExpressions(o => o.AddFunc("none", _ => null));
        builder.Services.AddSingleton<ILoggerProvider>(services =>
        {
            _ = services.GetRequiredService<IConfiguration>()["B"];
            return _log;
        });
        using var services = builder.Services.BuildServiceProvider();

        var create = () => services.GetServices<IHostedService>().ToList();

        create.Should().Throw<ExpressionException>().Which.Keys.Should().Equal("A", "B");
    }

    [Fact]
    public void The_source_is_not_asked_when_the_level_is_off()
    {
        using var factory = _log.CreateFactory(LogLevel.Information);
        var source = new TestSource("Db", "~{stand}");
        var root = new ConfigurationBuilder().Add(source)
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.LoggerFactory = factory;
                o.AddFunc("stand", _ => "abc-50");
            })
            .Build();

        root["Db"].Should().Be("abc-50");

        source.NameReads.Should().Be(0);
        _log.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Entries_from_before_the_start_are_written_at_the_start_and_later_ones_at_once()
    {
        var builder = CreateBuilder(("B", "~{stand}"), ("A", "~{stand}"), ("C", "~{next}~{{"), ("D", "plain"));
        builder.AddConfigurationExpressions(o => o.AddFunc("stand", _ => Secret));
        _ = builder.Configuration["B"];
        builder.AddConfigurationExpressions(o => o.AddFunc("next", _ => Secret));
        builder.Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(_log));
        using var host = builder.Build();
        _log.Entries.Should().BeEmpty();

        await host.StartAsync(TestContext.Current.CancellationToken);

        Texts.Select(text => text[..text.IndexOf(' ')]).Should().Equal("B:", "A:", "C:", "Expressions");
        _log.Entries[^1].Should().Match<LogEntry>(entry => entry.Level == LogLevel.Information && entry.Id == 2);
        Texts.Last().Should().MatchRegex(@"^Expressions were replaced in 3 values\. Functions ran 2 times and took \d+ ms\.$");

        var configuration = host.Services.GetRequiredService<IConfiguration>();
        configuration["D"] = "~{stand}";
        _ = configuration["D"];
        Texts.Last().Should().StartWith("D: replaced ~{stand}. Source: ");
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task The_factory_of_the_options_wins_over_the_one_of_the_host()
    {
        var other = new RecordingLoggerProvider();
        var builder = CreateBuilder(("A", "~{stand}"));
        builder.AddConfigurationExpressions(o =>
        {
            o.LoggerFactory = _factory;
            o.AddFunc("stand", _ => "");
        });
        builder.Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(other));
        using var host = builder.Build();

        await host.StartAsync(TestContext.Current.CancellationToken);

        _log.Entries.Should().HaveCount(2);
        other.Entries.Should().BeEmpty();
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_failed_check_writes_no_summary()
    {
        var builder = CreateBuilder(("A", "~{stand}"), ("B", "~{none}"));
        builder.AddConfigurationExpressions(o => o.AddFunc("stand", _ => "").AddFunc("none", _ => null));
        builder.Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(_log));
        using var host = builder.Build();

        var start = () => host.StartAsync(TestContext.Current.CancellationToken);

        await start.Should().ThrowAsync<ExpressionException>();
        _log.Entries.Select(entry => entry.Id).Should().Equal(1, 6);
    }

    [Fact]
    public void Numbers_are_shown_without_the_culture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            _host.Options.AddFunc("stand", _ =>
            {
                _host.Time.Advance(TimeSpan.FromSeconds(1.5));
                return "";
            });

            _host.Evaluate("~{stand}");

            Texts.Should().ContainSingle().Which.Should().Contain("in 1500 ms");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    private static LogEntry Replaced(string text) =>
        new(RecordingLoggerProvider.ExpressionsCategory, LogLevel.Debug, 1, text);

    private static string KeyOf(string text) => text[..text.IndexOf(':')];

    private void AddStandAndFail() => _host.Options
        .AddFunc("stand", _ => "")
        .AddFunc("fail", _ => throw new InvalidDataException()).AddFallback("fail", _ => "");

    private static HostApplicationBuilder CreateBuilder(params (string Key, string Value)[] values)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new() { EnvironmentName = "Development" });
        builder.Configuration.AddInMemoryCollection(values.Select(value => KeyValuePair.Create(value.Key, (string?)value.Value)));
        return builder;
    }

    private sealed class OpenExtension : ExpressionExtension<ContosoContext>
    {
        protected override bool ShowsResults => true;

        protected override ContosoContext CreateContext(ExpressionContext context) => new(context);

        protected internal override void AddBuiltIns() => AddFunc("branch", _ => "feature-abc-50");
    }
}
