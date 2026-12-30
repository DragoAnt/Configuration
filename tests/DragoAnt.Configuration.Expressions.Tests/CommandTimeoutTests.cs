using DragoAnt.Configuration.Expressions.Evaluation;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class CommandTimeoutTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Longest = TimeSpan.FromMilliseconds(int.MaxValue);

    private readonly EvaluatorHost _host = new();
    private int _runs;

    public static TheoryData<TimeSpan> WrongTimes =>
        [TimeSpan.Zero, TimeSpan.FromTicks(-1), TimeSpan.FromMilliseconds(-2), Longest + TimeSpan.FromMilliseconds(1), TimeSpan.MaxValue];

    [Fact]
    public void The_time_of_an_extension_replaces_the_one_of_the_options()
    {
        AddSlow();

        _host.Fail("~{slow}").Message.Should().Contain("took longer than 0.05 s").And.Contain("FunctionTimeout");
        _host.Fail("~{next}").Message.Should().Contain("was not called").And.Contain("took longer than 0.05 s");
    }

    [Fact]
    public void Other_functions_keep_the_time_of_the_options()
    {
        _host.Options.FunctionTimeout = Short;
        _host.Options
            .AddExtension<ContosoExtension>(x =>
            {
                x.FunctionTimeout = TimeSpan.FromMinutes(1);
                x.AddFunc("long", ctx => Wait(ctx, TimeSpan.FromMilliseconds(300)));
            })
            .AddFunc("other", ctx => Wait(ctx, TimeSpan.FromSeconds(10)));

        _host.Evaluate("~{long}").Should().Be("done");
        _host.Fail("~{other}").Message.Should().Contain("took longer than 0.05 s");
    }

    [Fact]
    public void A_callback_that_throws_at_the_timeout_does_not_hide_the_timeout()
    {
        _host.Options.FunctionTimeout = Short;
        _host.Options.AddFunc("db", ctx =>
        {
            using var stop = ctx.CancellationToken.Register(() => throw new InvalidDataException("hunter2"));
            return Wait(ctx, TimeSpan.FromSeconds(10));
        });

        _host.Fail("~{db}").Message.Should().Contain("took longer than 0.05 s").And.NotContain("hunter2");
    }

    [Fact]
    public void A_timeout_is_kept_for_the_time_of_the_extension()
    {
        AddSlow();
        _host.Fail("~{slow}");

        _host.Time.Advance(Short - TimeSpan.FromTicks(1));
        _host.Fail("~{slow}");
        _host.Fail("~{next}");
        _runs.Should().Be(1);

        _host.Time.Advance(TimeSpan.FromTicks(1));
        _host.SetLongLimit();
        _host.Evaluate("~{next} ~{slow}").Should().Be("next late");
    }

    [Fact]
    public void A_failure_is_kept_for_the_time_of_the_extension()
    {
        var limit = TimeSpan.FromMinutes(5);
        _host.Options.AddExtension<ContosoExtension>(x =>
        {
            x.FunctionTimeout = limit;
            x.AddFunc("once", _ => ++_runs == 1 ? throw new InvalidDataException() : "late");
        });
        _host.Fail("~{once}");

        _host.Time.Advance(limit - TimeSpan.FromTicks(1));
        _host.Fail("~{once}");

        _host.Time.Advance(TimeSpan.FromTicks(1));
        _host.Evaluate("~{once}").Should().Be("late");
    }

    [Fact]
    public async Task A_parallel_call_waits_for_the_time_of_the_extension()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        _host.Options.AddExtension<ContosoExtension>(x =>
        {
            x.FunctionTimeout = Short;
            x.AddFunc("busy", _ =>
            {
                started.Set();
                release.Wait(TimeSpan.FromSeconds(20), cancellation);
                return "done";
            });
        });
        _ = _host.Evaluator;
        var first = Read(() => _host.Fail("~{busy}").Message);
        started.Wait(cancellation);

        try
        {
            var second = await Read(() => _host.Fail("~{busy}").Message).WaitAsync(TimeSpan.FromSeconds(15), cancellation);
            second.Should().Contain("reads itself").And
                .Contain("a parallel call of the same function takes longer than 0.05 s").And.Contain("FunctionTimeout");
        }
        finally
        {
            release.Set();
        }

        (await first).Should().Contain("took longer than 0.05 s");

        Task<string> Read(Func<string> read) =>
            Task.Factory.StartNew(read, cancellation, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    [Fact]
    public async Task A_parallel_call_gets_the_timeout_of_a_call_that_ends_just_after_its_time()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var started = new ManualResetEventSlim();
        _host.Options.FunctionTimeout = Short;
        _host.Options.AddFunc("late", _ =>
        {
            started.Set();
            Thread.Sleep(1000);
            return "done";
        });
        _ = _host.Evaluator;
        var first = Task.Factory.StartNew(
            () => _host.Fail("~{late}").Message,
            cancellation,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        started.Wait(cancellation);

        _host.Fail("~{late}").Message.Should().Contain("took longer than 0.05 s");

        (await first).Should().Contain("took longer than 0.05 s");
    }

    [Fact]
    public async Task A_parallel_call_waits_for_the_function_and_its_fallback()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var limit = TimeSpan.FromSeconds(1);
        var cache = new ResultCache(extraWait: TimeSpan.Zero);
        using var started = new ManualResetEventSlim();
        _host.Options.AddFunc("slow", _ => null).AddFallback("slow", _ => null);
        _host.Options.Registry.TryGet("slow", out var function).Should().BeTrue();
        var first = Task.Factory.StartNew(
            () => cache.Get(function!, [], limit, _ => RunLongerThanTheLimit(), out var _),
            cancellation,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        started.Wait(cancellation);

        cache.Get(function!, [], limit, _ => new("second"), out var time).Value.Should().Be("first");

        time.Should().BeNull();
        (await first).Value.Should().Be("first");

        Result RunLongerThanTheLimit()
        {
            started.Set();
            Thread.Sleep(limit * 1.5);
            return new("first");
        }
    }

    [Fact]
    public void The_longest_time_can_be_used()
    {
        _host.Options.FunctionTimeout = Longest;
        _host.Options.AddFunc("stand", _ => "abc-50").AddFunc("none", _ => null).AddFallback("none", _ => "code");

        _host.Evaluate("~{stand} ~{none}").Should().Be("abc-50 code");
    }

    [Fact]
    public void A_later_add_of_the_extension_changes_the_time()
    {
        AddSlow();
        _host.Fail("~{slow}").Message.Should().Contain("0.05 s");

        _host.Options.AddExtension<ContosoExtension>(x => x.FunctionTimeout = TimeSpan.FromMilliseconds(70));
        FailAgain("0.07 s");

        _host.Options.FunctionTimeout = TimeSpan.FromMilliseconds(90);
        _host.Options.AddExtension<ContosoExtension>(x => x.FunctionTimeout = null);
        FailAgain("0.09 s");

        void FailAgain(string expected)
        {
            _host.Time.Advance(TimeSpan.FromSeconds(1));
            _runs = 0;
            _host.Fail("~{slow}").Message.Should().Contain(expected);
        }
    }

    [Fact]
    public void A_call_that_throws_does_not_change_the_time()
    {
        ContosoExtension? extension = null;
        var builder = new ConfigurationManager();
        builder.AddExpressions(ExpressionMode.Expand, o => o.AddExtension<ContosoExtension>(x =>
        {
            extension = x;
            x.FunctionTimeout = Short;
        }));

        var add = () => builder.AddExpressions(ExpressionMode.Expand, o => o
            .AddExtension<ContosoExtension>(x => x.FunctionTimeout = TimeSpan.FromMinutes(1))
            .AddFunc("a", _ => ""));

        add.Should().Throw<ExpressionException>();
        extension!.FunctionTimeout.Should().Be(Short);
    }

    [Theory]
    [MemberData(nameof(WrongTimes))]
    public void A_time_that_cannot_be_waited_for_is_an_error(TimeSpan time)
    {
        var extension = new ContosoExtension { FunctionTimeout = Short };
        var options = new ExpressionOptions { FunctionTimeout = Short };

        foreach (var set in new Action[] { () => extension.FunctionTimeout = time, () => options.FunctionTimeout = time })
        {
            set.Should().Throw<ArgumentOutOfRangeException>().Which.Message.Should()
                .Contain("FunctionTimeout must be more than zero and at most 24 days and 20 hours, or Timeout.InfiniteTimeSpan.").And
                .Contain("Fix: ").And.EndWith("#bad-timeout");
        }

        extension.FunctionTimeout.Should().Be(Short);
        options.FunctionTimeout.Should().Be(Short);
    }

    private static string Wait(ExpressionContext context, TimeSpan time)
    {
        context.CancellationToken.WaitHandle.WaitOne(time);
        context.CancellationToken.ThrowIfCancellationRequested();
        return "done";
    }

    private void AddSlow()
    {
        _host.Options.FunctionTimeout = TimeSpan.FromSeconds(2);
        _host.Options.AddExtension<ContosoExtension>(x =>
        {
            x.FunctionTimeout = Short;
            x.AddFunc("slow", ctx => ++_runs > 1 ? "late" : Wait(ctx, TimeSpan.FromSeconds(10)))
                .AddFunc("next", _ => "next");
        });
    }
}
