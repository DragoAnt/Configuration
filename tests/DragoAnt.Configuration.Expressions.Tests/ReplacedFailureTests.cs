using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class ReplacedFailureTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);

    private readonly EvaluatorHost _host = new();
    private int _runs;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Keys_with_a_text_give_the_same_answer_before_and_after_the_store_works_again(bool hasFallbackInCode)
    {
        AddLocked(hasFallbackInCode);
        _host.Evaluate("~{pwd ?? dev}", "A").Should().Be("dev");
        _host.Evaluate("~{pwd ?? dev}", "B").Should().Be("dev");

        WaitForTheEndOfTheFailure();
        _host.Evaluate("~{pwd ?? dev}", "A").Should().Be("dev");
        _host.Evaluate("~{pwd}", "Other").Should().Be("real");

        _host.Evaluate("~{pwd ?? dev}", "A").Should().Be("dev");
        _host.Evaluate("~{pwd ?? dev}", "B").Should().Be("dev");
        _host.Evaluate("~{pwd ?? new}", "C").Should().Be("new");
        _runs.Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_key_without_a_text_recovers(bool hasFallbackInCode)
    {
        AddLocked(hasFallbackInCode);
        _host.Evaluate("~{pwd ?? dev}", "A").Should().Be("dev");
        _host.Fail("~{pwd}").Message.Should().Contain("failed with InvalidDataException");
        _runs.Should().Be(1);

        WaitForTheEndOfTheFailure();

        _host.Evaluate("~{pwd}").Should().Be("real");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failure_that_no_text_replaced_ends_after_the_time(bool hasFallbackInCode)
    {
        AddLocked(hasFallbackInCode);
        _host.Fail("~{pwd}").Message.Should().Contain("failed with InvalidDataException");

        WaitForTheEndOfTheFailure();

        _host.Evaluate("~{pwd ?? dev}").Should().Be("real");
        _host.Evaluate("~{pwd}").Should().Be("real");
        _runs.Should().Be(2);
    }

    [Fact]
    public void A_failure_that_ends_while_the_text_is_evaluated_stays_replaced()
    {
        AddLocked(hasFallbackInCode: false);
        List<string> inside = [];
        _host.Options.AddFunc("text", _ =>
        {
            WaitForTheEndOfTheFailure();
            inside.Add(_host.Evaluate("~{pwd}", "Other"));
            inside.Add(_host.Evaluate("~{pwd ?? dev}", "Another"));
            return "dev";
        });

        _host.Evaluate("~{pwd ?? ~{text}}").Should().Be("dev");

        inside.Should().Equal("real", "dev");
        _host.Evaluate("~{pwd ?? ~{text}}").Should().Be("dev");
    }

    [Theory]
    [InlineData("~{pwd ?? ~{none}}")]
    [InlineData("~{pwd ?? dev | broken}")]
    public void A_failure_is_replaced_also_when_the_text_gives_an_error(string text)
    {
        AddLocked(hasFallbackInCode: false);
        _host.Options.AddFunc("none", _ => null).AddFormat("broken", _ => throw new InvalidDataException());
        _host.Fail(text);

        WaitForTheEndOfTheFailure();

        _host.Fail(text);
        _host.Evaluate("~{pwd ?? dev}").Should().Be("dev");
        _host.Evaluate("~{pwd}").Should().Be("real");
    }

    [Fact]
    public void Another_argument_is_another_call()
    {
        AddContoso(x => x.AddFunc("get", (_, name) => ++_runs == 1 ? throw new InvalidDataException() : $"{name} {_runs}"));

        _host.Evaluate("~{get(a) ?? dev}").Should().Be("dev");

        _host.Evaluate("~{get(b) ?? dev}").Should().Be("b 2");
        _host.Evaluate("~{get('a') ?? dev}").Should().Be("dev");
    }

    [Fact]
    public void A_skipped_call_ends_with_the_block_of_its_extension()
    {
        AddContoso(x =>
        {
            x.FunctionTimeout = Short;
            x.AddFunc("next", _ => $"next {++_runs}").AddFunc("used", _ => "late").AddFunc("slow", ctx =>
            {
                ctx.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
                throw new OperationCanceledException();
            });
        });
        _host.Fail("~{slow}");
        _host.Time.Advance(Short / 2);
        _host.Fail("~{next}").Message.Should().Contain("was not called");
        _host.Evaluate("~{used ?? dev}").Should().Be("dev");

        _host.Time.Advance(Short / 2);
        _host.SetLongLimit();

        _host.Evaluate("~{next ?? dev}").Should().Be("next 1");
        _host.Evaluate("~{used ?? dev}").Should().Be("dev");
        _host.Evaluate("~{used}").Should().Be("late");
    }

    [Fact]
    public void A_replaced_failure_is_a_warning_with_its_first_reason_for_each_key()
    {
        var log = new RecordingLoggerProvider();
        using var factory = log.CreateFactory();
        _host.Options.LoggerFactory = factory;
        AddLocked(hasFallbackInCode: false);
        _host.Evaluate("~{pwd ?? dev}", "A");
        WaitForTheEndOfTheFailure();
        _host.Evaluate("~{pwd}", "Other");

        _host.Evaluate("~{pwd ?? dev}", "B");

        const string end = "uses its fallback in the text (??), because the function failed with InvalidDataException. "
            + "The value stays until the application ends.";
        log.Entries.Where(entry => entry.Id == 3).Select(entry => entry.Text).Should().Equal(
            $"A: ~{{pwd ?? ***}} {end}",
            $"B: ~{{pwd ?? ***}} {end}");
    }

    [Fact]
    public void A_replaced_failure_stays_when_the_providers_are_built_again()
    {
        var limit = TimeSpan.FromSeconds(1);
        var manager = new ConfigurationManager();
        manager.AddInMemoryCollection([new("Db", "~{pwd ?? dev}"), new("Other", "~{pwd}")]);
        manager.AddExpressions(ExpressionMode.Expand, o => o.AddExtension<ContosoExtension>(x =>
        {
            x.FallbackOnFailure = true;
            x.FunctionTimeout = limit;
            x.AddFunc("pwd", _ => ++_runs == 1 ? throw new InvalidDataException() : "real");
        }));
        manager["Db"].Should().Be("dev");

        ((IConfigurationBuilder)manager).Sources.Insert(0, new TestSource("New", "1"));
        Thread.Sleep(limit + Short);

        manager["Other"].Should().Be("real");
        manager["Db"].Should().Be("dev");
    }

    private void WaitForTheEndOfTheFailure() => _host.Time.Advance(_host.Options.FunctionTimeout);

    private void AddLocked(bool hasFallbackInCode) => AddContoso(x =>
    {
        x.AddFunc("pwd", _ => ++_runs == 1 ? throw new InvalidDataException() : "real");
        if (hasFallbackInCode)
            x.AddFallback("pwd", _ => null);
    });

    private void AddContoso(Action<ContosoExtension> configure) => _host.Options.AddExtension<ContosoExtension>(x =>
    {
        x.FallbackOnFailure = true;
        configure(x);
    });
}
