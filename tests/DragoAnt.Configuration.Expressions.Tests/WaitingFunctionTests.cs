namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A function that asks a person has no limit; with a limit, a value that comes after it is not used.</summary>
public sealed class WaitingFunctionTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);

    private readonly EvaluatorHost _host = new() { ExtraWait = TimeSpan.Zero };
    private int _runs;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_second_thread_waits_without_a_limit_and_gets_the_same_result(bool isOnExtension)
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var started = new ManualResetEventSlim();
        using var answered = new ManualResetEventSlim();
        _host.Options.FunctionTimeout = isOnExtension ? Short : Timeout.InfiniteTimeSpan;
        _host.Options.AddExtension<ContosoExtension>(x =>
        {
            x.FunctionTimeout = isOnExtension ? Timeout.InfiniteTimeSpan : null;
            x.AddFunc("ask", ctx =>
            {
                started.Set();
                answered.Wait(TimeSpan.FromSeconds(20), cancellation).Should().BeTrue();
                ctx.CancellationToken.IsCancellationRequested.Should().BeFalse();
                return $"answer {Interlocked.Increment(ref _runs)}";
            });
        });
        _ = _host.Evaluator;

        var first = Read();
        started.Wait(cancellation);
        var second = Read();
        await Task.Delay(TimeSpan.FromMilliseconds(500), cancellation);
        second.IsCompleted.Should().BeFalse("it waits for the first one: {0}", second.Exception?.Message);
        answered.Set();

        (await Task.WhenAll(first, second)).Should().Equal("answer 1", "answer 1");

        Task<string> Read() => Task.Factory.StartNew(
            () => _host.Evaluate("~{ask}"),
            cancellation,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    [Fact]
    public void A_failure_without_a_limit_is_kept_for_30_seconds()
    {
        _host.Options.FunctionTimeout = Timeout.InfiniteTimeSpan;
        _host.Options.AddFunc("once", _ => ++_runs == 1 ? throw new InvalidDataException() : "value");
        _host.Fail("~{once}");

        _host.Time.Advance(TimeSpan.FromSeconds(30) - TimeSpan.FromTicks(1));
        _host.Fail("~{once}");
        _host.Time.Advance(TimeSpan.FromTicks(1));

        _host.Evaluate("~{once}").Should().Be("value");
    }

    [Fact]
    public void A_function_without_a_limit_that_reads_itself_is_an_error()
    {
        _host.Options.FunctionTimeout = Timeout.InfiniteTimeSpan;
        _host.Options.AddFunc("own", _ => _host.EvaluateKey("Main"));
        _host.Values["Main"] = "~{own}";

        _host.FailKey("Main").Message.Should().Contain("reads itself, because its function reads a key that needs the same call.").And
            .NotContain("parallel");
    }

    [Theory]
    [InlineData("value")]
    [InlineData("null")]
    [InlineData("no value")]
    public void An_end_after_the_timeout_is_not_used(string end)
    {
        AddLate(isReplacedByText: false, end);

        _host.Fail("~{late ?? dev}").Message.Should().Contain("took longer than 0.05 s");
        _host.Fail("~{next}").Message.Should().Contain("was not called");

        _host.Time.Advance(Short);
        _host.SetLongLimit();
        _host.Evaluate("~{next} ~{late ?? dev}").Should().Be("next in time");
        _runs.Should().Be(2);
    }

    [Fact]
    public void The_fallback_in_the_text_replaces_a_late_value_when_the_extension_allows_it()
    {
        AddLate(isReplacedByText: true, "value");

        _host.Evaluate("~{late ?? dev}").Should().Be("dev");
    }

    [Fact]
    public void A_late_value_of_a_fallback_in_code_is_not_used()
    {
        _host.Options.FunctionTimeout = Short;
        _host.Options.AddFunc("none", _ => null).AddFallback("none", ctx =>
        {
            ctx.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            return "late";
        });

        _host.Fail("~{none ?? dev}").Message.Should().Contain("took longer than 0.05 s in its fallback");
    }

    [Fact]
    public void An_own_error_after_the_timeout_keeps_its_text()
    {
        AddLate(isReplacedByText: false, "error");

        _host.Fail("~{late}").Message.Should().Contain("failed: it is locked.").And.Contain("Fix: unlock it.");
    }

    private void AddLate(bool isReplacedByText, string end) => _host.Options.AddExtension<ContosoExtension>(x =>
    {
        x.FunctionTimeout = Short;
        x.FallbackOnFailure = isReplacedByText;
        x.AddFunc("next", _ => "next").AddFunc("late", ctx =>
        {
            if (++_runs > 1)
                return "in time";

            ctx.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            return end switch
            {
                "null" => null,
                "no value" => throw ctx.NoValue(),
                "error" => throw ctx.Fail("it is locked.", "unlock it."),
                _ => "late",
            };
        });
    });
}
