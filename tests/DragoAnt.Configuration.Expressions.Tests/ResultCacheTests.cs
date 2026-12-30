using System.Diagnostics;
using System.Globalization;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class ResultCacheTests
{
    private readonly EvaluatorHost _host = new();
    private int _runs;

    [Fact]
    public void The_same_call_in_two_keys_runs_once()
    {
        _host.Options.AddFuncAny("count", (_, _) => $"{++_runs}");

        _host.Evaluate("~{count(a, b)}", "A").Should().Be("1");
        _host.Evaluate("~{count( 'a' ,b)}", "B").Should().Be("1");
    }

    [Fact]
    public void Other_arguments_run_the_function_again()
    {
        _host.Options.AddFuncAny("count", (_, _) => $"{++_runs}").AddFuncAny("other", (_, _) => $"{++_runs}");

        string[] calls =
        [
            "count", "count('')", "count('','')", "count(a, b)", "count(ab)", "count('a,b')", "count('a|b')", "count('1:a')", "other",
        ];
        var results = calls.Select(call => _host.Evaluate($"~{{{call}}}")).ToList();

        results.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Two_configurations_share_nothing()
    {
        var other = new EvaluatorHost();
        _host.Options.AddFunc("count", _ => $"{++_runs}");
        other.Options.AddFunc("count", _ => $"{++_runs}");

        _host.Evaluate("~{count}").Should().Be("1");
        other.Evaluate("~{count}").Should().Be("2");
    }

    [Fact]
    public void A_failure_is_kept_and_shown_for_each_key()
    {
        _host.Options.AddFunc("fail", _ =>
        {
            _runs++;
            throw new InvalidDataException();
        });

        _host.Fail("~{fail}", "A").Message.Should().StartWith("A: ~{fail} ");
        _host.Fail("~{fail}", "B").Message.Should().StartWith("B: ~{fail} ");
        _runs.Should().Be(1);
    }

    [Fact]
    public void A_missing_value_is_kept()
    {
        _host.Options.AddFunc("none", _ =>
        {
            _runs++;
            return null;
        });

        _host.Evaluate("~{none ?? a}~{none ?? b}").Should().Be("ab");

        _runs.Should().Be(1);
    }

    [Fact]
    public async Task Parallel_reads_run_the_function_once()
    {
        const int readers = 8;
        var cancellation = TestContext.Current.CancellationToken;
        using var start = new Barrier(readers);
        _host.Options.AddFunc("count", _ =>
        {
            Thread.Sleep(100);
            return $"{Interlocked.Increment(ref _runs)}";
        });
        _ = _host.Evaluator;

        var reads = Enumerable.Range(0, readers).Select(index => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait(cancellation);
                return _host.Evaluate("~{count}", $"Key{index}");
            },
            cancellation,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default));

        (await Task.WhenAll(reads)).Should().AllBe("1");
    }

    [Fact]
    public void A_function_that_reads_its_own_key_is_an_error()
    {
        _host.Options.AddFunc("own", _ => _host.EvaluateKey("A"));
        _host.Values["A"] = "~{own}";

        for (var i = 0; i < 2; i++)
        {
            var error = _host.FailKey("A");
            error.Keys.Should().Equal("A");
            error.Message.Should().StartWith("A: ~{own} reads itself").And
                .Contain("a parallel call of the same function takes longer than 30 s").And.Contain("Fix: ").And.Contain("Docs: ");
        }
    }

    [Fact]
    public void A_function_that_reads_a_key_with_the_same_call_is_an_error()
    {
        _host.Options.AddFunc("own", _ => _host.EvaluateKey("A"));
        _host.Values["A"] = "~{own}";

        _host.Fail("~{own}", "B").Message.Should().Contain("reads itself");
    }

    [Fact]
    public void A_function_can_read_another_key()
    {
        _host.Options.AddFunc("read", (_, key) => _host.EvaluateKey(key));
        _host.Values["A"] = "~{read(B)}";
        _host.Values["B"] = "~{read(C)}";
        _host.Values["C"] = "1";

        _host.EvaluateKey("A").Should().Be("1");
    }

    [Fact]
    public async Task Two_threads_that_need_each_other_end_with_an_error()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var both = new Barrier(2);
        _host.Options.FunctionTimeout = TimeSpan.FromSeconds(1);
        _host.Options.AddFunc("read", (_, key) =>
        {
            if (Interlocked.Increment(ref _runs) <= 2)
                both.SignalAndWait(TimeSpan.FromSeconds(5), cancellation);
            return _host.EvaluateKey(key);
        });
        _host.Values["A"] = "~{read(B)}";
        _host.Values["B"] = "~{read(A)}";
        _ = _host.Evaluator;

        var reads = new[] { "A", "B" }.Select(key => Task.Factory.StartNew(
            () => _host.FailKey(key).Message,
            cancellation,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default));
        var messages = await Task.WhenAll(reads).WaitAsync(TimeSpan.FromSeconds(20), cancellation);

        messages.Should().AllSatisfy(message => message.Should().Contain("reads itself"));
        _runs.Should().BeInRange(2, 3, "the error is not kept, so the thread that waits longer can call the function again");
    }

    [Fact]
    public void A_function_that_failed_is_called_again_after_the_time()
    {
        _host.Options.AddFunc("once", _ => ++_runs == 1 ? throw new InvalidDataException() : $"run {_runs}");
        _host.Fail("~{once}").Message.Should().Contain("InvalidDataException");

        _host.Time.Advance(_host.Options.FunctionTimeout - TimeSpan.FromTicks(1));
        _host.Fail("~{once}").Message.Should().Contain("InvalidDataException");
        _runs.Should().Be(1);

        _host.Time.Advance(TimeSpan.FromTicks(1));
        _host.Evaluate("~{once}").Should().Be("run 2");

        _host.Time.Advance(TimeSpan.FromDays(1));
        _host.Evaluate("~{once}").Should().Be("run 2");
    }

    [Fact]
    public void A_missing_value_is_not_asked_again_after_the_time()
    {
        _host.Options.AddFunc("none", _ => ++_runs == 1 ? null : "late");
        _host.Evaluate("~{none ?? a}").Should().Be("a");

        _host.Time.Advance(TimeSpan.FromDays(1));

        _host.Evaluate("~{none ?? a}").Should().Be("a");
        _runs.Should().Be(1);
    }

    [Fact]
    public void A_timeout_releases_the_whole_extension_after_the_time()
    {
        var limit = TimeSpan.FromMilliseconds(50);
        _host.Options.FunctionTimeout = limit;
        _host.Options.AddExtension<ContosoExtension>(x => x
            .AddFunc("slow", ctx =>
            {
                if (++_runs > 1)
                    return "late";
                ctx.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
                throw new OperationCanceledException();
            })
            .AddFunc("next", _ => "next"));
        _host.Fail("~{slow}").Message.Should().Contain("took longer than");

        _host.Time.Advance(limit / 2);
        _host.Fail("~{next}").Message.Should().Contain("was not called");
        _host.Fail("~{slow}").Message.Should().Contain("took longer than");
        _runs.Should().Be(1);

        _host.Time.Advance(limit / 2);
        _host.SetLongLimit();
        _host.Evaluate("~{next} ~{slow}").Should().Be("next late");
    }

    [Fact]
    public void A_timeout_inside_the_result_of_a_task_is_recognised()
    {
        _host.Options.FunctionTimeout = TimeSpan.FromMilliseconds(50);
        _host.Options.AddExtension<ContosoExtension>(x => x
            .AddFunc("slow", ctx => Wait(ctx.CancellationToken).Result)
            .AddFunc("next", _ => "next"));

        _host.Fail("~{slow}").Message.Should().Contain("took longer than").And.NotContain("AggregateException");
        _host.Fail("~{next}").Message.Should().Contain("was not called");

        static async Task<string> Wait(CancellationToken cancellation)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), cancellation).ConfigureAwait(false);
            return "";
        }
    }

    [Fact]
    public async Task After_a_timeout_the_extension_is_not_called_again()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var temp = new TempFolder();
        using var stop = new CancellationTokenSource();
        var file = Path.Combine(temp.Path, "id.txt");
        var id = 0;
        _host.Options.FunctionTimeout = TimeSpan.FromSeconds(1);
        _host.Options
            .AddExtension<ContosoExtension>(x => x
                .AddFunc("before", _ => "1")
                .AddFunc("slow", ctx =>
                {
                    // The command gets its own token: the time limit must not kill the probe before it wrote its id.
                    var command = new ExpressionContext(null, stop.Token);
                    var run = Task.Run(() => command.RunCommand(Probe.File, "sleep", file), cancellation);
                    id = Probe.ReadProcessId(file, cancellation).GetAwaiter().GetResult();
                    ctx.CancellationToken.WaitHandle.WaitOne();
                    stop.Cancel();
                    return run.GetAwaiter().GetResult();
                })
                .AddFunc("next", _ => $"{++_runs}"))
            .AddFunc("free", _ => "2");
        _host.Evaluate("~{before}").Should().Be("1");
        var watch = Stopwatch.StartNew();

        _host.Fail("~{slow ?? x}").Message.Should().StartWith("Main: ~{slow ?? ***} took longer than 1 s").And
            .Contain("test.json").And.Contain("FunctionTimeout");

        watch.Elapsed.Should().BeGreaterThan(TimeSpan.FromSeconds(0.9)).And.BeLessThan(TimeSpan.FromMinutes(5));
        _host.Fail("~{next}", "B").Message.Should().StartWith("B: ~{next} ").And.Contain("took longer than 1 s");
        _runs.Should().Be(0);
        _host.Evaluate("~{before}~{free}").Should().Be("12");

        await Probe.WaitForEnd(id, cancellation);
    }

    [Fact]
    public void A_cancellation_that_is_not_the_time_limit_is_a_failure_of_the_function()
    {
        _host.Options.AddExtension<ContosoExtension>(x => x
            .AddFunc("stopped", _ => throw new OperationCanceledException("hunter2"))
            .AddFunc("next", _ => "1"));

        _host.Fail("~{stopped}").Message.Should()
            .StartWith("Main: ~{stopped} failed with OperationCanceledException.").And.NotContain("hunter2");

        _host.Evaluate("~{next}").Should().Be("1");
    }

    [Fact]
    public void The_time_limit_is_shown_without_the_culture()
    {
        _host.Options.FunctionTimeout = TimeSpan.FromMilliseconds(50);
        _host.Options.AddFunc("slow", ctx =>
        {
            ctx.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            ctx.CancellationToken.ThrowIfCancellationRequested();
            return "";
        });

        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            _host.Fail("~{slow}").Message.Should().Contain("took longer than 0.05 s");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
