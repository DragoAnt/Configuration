namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class ReadsItselfTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);

    private readonly EvaluatorHost _host = new() { ExtraWait = TimeSpan.Zero };
    private int _runs;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_function_that_reads_itself_is_an_error_and_works_afterwards(bool hasFallbackInCode)
    {
        _host.Values["Level"] = "~{stand ?? dev}";
        AddContoso(x =>
        {
            x.AddFunc("stand", _ => ++_runs == 1 ? _host.EvaluateKey("Level") : "real");
            if (hasFallbackInCode)
                x.AddFallback("stand", _ => "code");
        });

        _host.FailKey("Level").Message.Should().StartWith("Level: ~{stand ?? ***} reads itself");

        _host.Evaluate("~{stand}", "Other").Should().Be("real");
        _host.EvaluateKey("Level").Should().Be("real");
    }

    [Fact]
    public void A_fallback_in_code_that_reads_itself_is_an_error_and_works_afterwards()
    {
        _host.Values["Level"] = "~{stand ?? dev}";
        AddContoso(x => x
            .AddFunc("stand", _ => null)
            .AddFallback("stand", _ => ++_runs == 1 ? _host.EvaluateKey("Level") : "code"));

        _host.FailKey("Level").Message.Should().Contain("reads itself");

        _host.Evaluate("~{stand}", "Other").Should().Be("code");
    }

    [Theory]
    [InlineData("~{config(Loop)}", "reads itself")]
    [InlineData("~{config(~{name})}", "reads a key that has a wrong value")]
    [InlineData("~{config(Main)}", "cycle: ")]
    public void A_function_that_reads_itself_through_another_key_is_an_error_that_is_not_kept(string other, string expected)
    {
        _host.Values["Main"] = "~{read ?? dev}";
        _host.Values["Other"] = other;
        _host.Values["Loop"] = "~{read}";
        _host.Options.AddFunc("name", _ => "Loop");
        AddContoso(x => x.AddFunc("read", _ => ++_runs == 1 ? _host.EvaluateKey("Other") : "real"));

        _host.FailKey("Main").Message.Should().Contain(expected);

        _host.EvaluateKey("Main").Should().Be("real");
    }

    [Fact]
    public void A_function_that_reads_itself_on_another_thread_is_an_error_that_is_not_kept()
    {
        var cancellation = TestContext.Current.CancellationToken;
        _host.Values["Main"] = "~{own ?? dev}";
        AddContoso(x =>
        {
            x.FunctionTimeout = Short;
            x.AddFunc("own", _ => ++_runs > 1 ? "real" : Task.Factory.StartNew(
                () => _host.EvaluateKey("Main"),
                cancellation,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).Result);
        });

        _host.FailKey("Main").Message.Should().Contain("reads itself");

        _host.SetLongLimit();
        _host.EvaluateKey("Main").Should().Be("real");
    }

    [Theory]
    [InlineData("~{slow ?? dev}")]
    [InlineData("~{read ?? dev}")]
    public async Task A_slow_call_on_another_thread_is_an_error_and_spoils_nothing(string text)
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _host.Values["Slow"] = "~{slow}";
        AddContoso(x =>
        {
            x.FunctionTimeout = Short;
            x.AddFunc("read", _ => _host.EvaluateKey("Slow")).AddFunc("slow", ctx =>
            {
                if (Interlocked.Increment(ref _runs) > 1)
                    return "done";

                started.Set();
                release.Wait(TimeSpan.FromSeconds(20), cancellation);
                ctx.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
                return "late";
            });
        });
        _ = _host.Evaluator;
        var first = Task.Factory.StartNew(
            () => _host.FailKey("Slow").Message,
            cancellation,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        started.Wait(cancellation);

        try
        {
            _host.Fail(text).Message.Should().Contain("a parallel call of the same function takes longer than 0.05 s");
        }
        finally
        {
            release.Set();
        }

        (await first).Should().Contain("took longer than 0.05 s");
        _host.Time.Advance(Short);
        _host.SetLongLimit();
        _host.EvaluateKey("Slow").Should().Be("done");
        _host.Evaluate(text).Should().Be("done");
    }

    private void AddContoso(Action<ContosoExtension> configure) => _host.Options.AddExtension<ContosoExtension>(x =>
    {
        x.FallbackOnFailure = true;
        configure(x);
    });
}
