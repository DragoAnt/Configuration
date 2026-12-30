using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class FallbackTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Later = TimeSpan.FromDays(1);

    private readonly EvaluatorHost _host = new();
    private int _runs;
    private int _fallbackRuns;

    [Fact]
    public void A_value_needs_no_fallback()
    {
        _host.Options.AddFunc("stand", _ => "").AddFallback("stand", _ => $"{++_fallbackRuns}");

        _host.Evaluate("a~{stand ?? x}").Should().Be("a");

        _fallbackRuns.Should().Be(0);
    }

    [Fact]
    public void The_fallback_in_code_wins_over_the_one_in_the_text()
    {
        _host.Options.AddFunc("stand", _ => null).AddFallback("stand", _ => "code");

        _host.Evaluate("~{stand ?? text}").Should().Be("code");
        _host.Evaluate("~{stand}").Should().Be("code");
    }

    [Fact]
    public void A_fallback_after_a_failure_stays_when_the_function_would_work_again()
    {
        _host.Options
            .AddFunc("stand", _ => ++_runs == 1 ? throw new InvalidDataException() : "late")
            .AddFallback("stand", _ => $"code {++_fallbackRuns}");
        _host.Evaluate("~{stand}").Should().Be("code 1");

        _host.Time.Advance(Later);

        _host.Evaluate("~{stand}", "B").Should().Be("code 1");
        _runs.Should().Be(1);
    }

    [Fact]
    public void The_fallback_in_the_text_does_not_hide_a_failure()
    {
        AddContoso(fallbackOnFailure: false, x => x.AddFunc("stand", _ => throw new InvalidDataException()));

        _host.Fail("~{stand ?? text}").Message.Should().StartWith("Main: ~{stand ?? ***} failed with InvalidDataException.");
    }

    [Fact]
    public void An_extension_can_allow_the_fallback_in_the_text_after_a_failure()
    {
        AddContoso(fallbackOnFailure: true, x => x
            .AddFunc("stand", _ => ++_runs == 1 ? throw new InvalidDataException() : "late"));
        _host.Evaluate("~{stand ?? text}").Should().Be("text");

        _host.Time.Advance(Later);

        _host.Evaluate("~{stand ?? text}").Should().Be("text");
        _host.Fail("~{stand}").Message.Should().Contain("failed with InvalidDataException");
        _runs.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failure_that_no_text_replaced_ends_after_the_time(bool hasFallbackInCode)
    {
        AddLocked(hasFallbackInCode);
        _host.Fail("~{pwd}").Message.Should().Contain("failed with InvalidDataException");

        _host.Time.Advance(_host.Options.CommandTimeout);

        _host.Evaluate("~{pwd ?? dev}").Should().Be("real");
        _host.Evaluate("~{pwd}").Should().Be("real");
        _runs.Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_failure_stays_from_the_moment_a_text_replaced_it(bool hasFallbackInCode)
    {
        AddLocked(hasFallbackInCode);
        _host.Fail("~{pwd}");
        _host.Evaluate("~{pwd ?? dev}").Should().Be("dev");

        _host.Time.Advance(Later);

        _host.Evaluate("~{pwd ?? dev}", "Other").Should().Be("dev");
        _host.Fail("~{pwd}").Message.Should().Contain("failed with InvalidDataException");
        _runs.Should().Be(1);
    }

    [Theory]
    [InlineData("~{pwd ?? ~{none}}")]
    [InlineData("~{pwd ?? dev | broken}")]
    public void A_text_that_gave_an_error_did_not_replace_the_failure(string text)
    {
        AddLocked(hasFallbackInCode: false);
        _host.Options.AddFunc("none", _ => null).AddFormat("broken", _ => throw new InvalidDataException());
        _host.Fail(text);

        _host.Time.Advance(_host.Options.CommandTimeout);

        _host.Evaluate("~{pwd}").Should().Be("real");
    }

    [Fact]
    public void A_skipped_call_ends_with_the_block_of_its_extension()
    {
        AddContoso(fallbackOnFailure: true, x =>
        {
            x.CommandTimeout = Short;
            x.AddFunc("slow", WaitForTheLimit).AddFunc("next", _ => $"next {++_runs}").AddFunc("used", _ => "late");
        });
        _host.Fail("~{slow}");
        _host.Time.Advance(Short / 2);
        _host.Fail("~{next}").Message.Should().Contain("was not called");
        _host.Evaluate("~{used ?? dev}").Should().Be("dev");

        _host.Time.Advance(Short / 2);

        _host.Evaluate("~{next ?? dev}").Should().Be("next 1");
        _host.Evaluate("~{used ?? dev}").Should().Be("dev");
        _host.Fail("~{used}").Message.Should().Contain("was not called");
    }

    [Fact]
    public void A_timeout_is_a_failure()
    {
        AddContoso(fallbackOnFailure: true, x =>
        {
            x.CommandTimeout = Short;
            x.AddFunc("slow", WaitForTheLimit).AddFunc("slow2", WaitForTheLimit).AddFunc("next", _ => $"{++_runs}");
            x.AddFallback("slow", ctx => ctx.CancellationToken.IsCancellationRequested ? "old token" : "code");
            x.AddFallback("next", _ => "code of next");
        });

        _host.Evaluate("~{slow}").Should().Be("code");
        _host.Evaluate("~{next}").Should().Be("code of next", "the extension is not called again after a timeout");
        _host.Evaluate("~{slow2 ?? text}").Should().Be("text");

        _host.Time.Advance(Later);
        _host.Evaluate("~{slow} ~{next} ~{slow2 ?? text}").Should().Be("code code of next text");
        _runs.Should().Be(0);
    }

    [Fact]
    public void A_fallback_in_code_without_a_value_goes_to_the_next_step()
    {
        _host.Options
            .AddFunc("none", _ => null).AddFallback("none", _ => null)
            .AddFunc("fail", _ => throw new InvalidDataException()).AddFallback("fail", ctx => throw ctx.NoValue());
        AddContoso(fallbackOnFailure: true, x => x
            .AddFunc("open", _ => throw new InvalidDataException()).AddFallback("open", _ => null));

        _host.Evaluate("~{none ?? text}").Should().Be("text");
        _host.Fail("~{none}").Message.Should().Contain("has no value");
        _host.Fail("~{fail ?? text}").Message.Should().Contain("failed with InvalidDataException");
        _host.Evaluate("~{open ?? text}").Should().Be("text");
        _host.Fail("~{open}").Message.Should().Contain("failed with InvalidDataException");
    }

    [Fact]
    public void A_fallback_in_code_that_throws_is_an_error()
    {
        _host.Options
            .AddFunc("none", _ => null).AddFallback("none", _ => throw new InvalidDataException("hunter2"))
            .AddFunc("author", _ => null).AddFallback("author", ctx => throw ctx.Fail("it is locked.", "unlock it."));
        AddContoso(fallbackOnFailure: true, x => x
            .AddFunc("open", _ => throw new TimeoutException())
            .AddFallback("open", _ => throw new InvalidDataException("hunter2")));

        foreach (var name in new[] { "none", "open" })
        {
            _host.Fail($"~{{{name} ?? text}}").Message.Should()
                .StartWith($"Main: ~{{{name} ?? ***}} failed in its fallback with InvalidDataException.").And.NotContain("hunter2");
        }

        _host.Fail("~{author ?? text}").Message.Should().Contain("failed in its fallback: it is locked.").And.Contain("Fix: unlock it.");
    }

    [Fact]
    public void A_fallback_in_code_has_a_time_limit()
    {
        _host.Options.CommandTimeout = Short;
        _host.Options.AddFunc("none", _ => null).AddFallback("none", WaitForTheLimit);

        _host.Fail("~{none ?? text}").Message.Should().Contain("took longer than 0.05 s in its fallback");
    }

    [Fact]
    public void A_fallback_that_fails_is_tried_again_after_the_time()
    {
        _host.Options
            .AddFunc("none", _ => null)
            .AddFallback("none", _ => ++_fallbackRuns == 1 ? throw new InvalidDataException() : "code");
        _host.Fail("~{none}");
        _host.Fail("~{none}");

        _host.Time.Advance(_host.Options.CommandTimeout);

        _host.Evaluate("~{none}").Should().Be("code");
    }

    [Fact]
    public void A_fallback_gets_the_evaluated_arguments_and_runs_once_for_the_same_call()
    {
        _host.Options
            .AddFunc("stand", _ => "abc-50")
            .AddFunc("two", (_, _, _) => null)
            .AddFallback("two", (_, left, right) => $"{left}+{right}+{++_fallbackRuns}");

        _host.Evaluate("~{two(~{stand}, b)}", "A").Should().Be("abc-50+b+1");
        _host.Evaluate("~{two('abc-50', b)}", "B").Should().Be("abc-50+b+1");
        _host.Evaluate("~{two(a, b)}").Should().Be("a+b+2");
    }

    [Fact]
    public void Every_number_of_arguments_has_a_fallback()
    {
        _host.Options.ContentRoot = "root";
        _host.Options
            .AddFunc("zero", _ => null).AddFallback("zero", ctx => ctx.ContentRoot)
            .AddFunc("one", (_, _) => null).AddFallback("one", (_, first) => first)
            .AddFunc("three", (_, _, _, _) => null).AddFallback("three", (_, first, second, third) => first + second + third)
            .AddFuncAny("any", (_, _) => null).AddFallbackAny("any", (_, all) => string.Join('+', all));
        AddContoso(fallbackOnFailure: false, x => x
            .AddFunc("x-zero", _ => null).AddFallback("x-zero", ctx => ctx.Team)
            .AddFunc("x-one", (_, _) => null).AddFallback("x-one", (ctx, first) => $"{ctx.Team} {first}")
            .AddFunc("x-two", (_, _, _) => null).AddFallback("x-two", (_, first, second) => first + second)
            .AddFunc("x-three", (_, _, _, _) => null).AddFallback("x-three", (_, first, second, third) => first + second + third)
            .AddFunc("x-any", (_, _) => null).AddFallbackAny("x-any", (_, all) => string.Join('+', all)));

        _host.Evaluate("~{zero} ~{one(1)} ~{three(1, 2, 3)} ~{any(1, 2)}").Should().Be("root 1 123 1+2");
        _host.Evaluate("~{x-zero}, ~{x-one(1)}, ~{x-two(1, 2)}, ~{x-three(1, 2, 3)}, ~{x-any(1)}").Should()
            .Be("team of root, team of root 1, 12, 123, 1");
    }

    [Fact]
    public void A_fallback_can_be_added_before_its_function_and_in_a_later_call()
    {
        Apply(o => o.AddFallback("before", _ => "1").AddFunc("before", _ => null).AddFunc("after", _ => null));
        Apply(o => o.AddFallback("after", _ => "2"));

        _host.Evaluate("~{before}~{after}").Should().Be("12");
    }

    [Fact]
    public void A_fallback_for_an_unknown_function_is_an_error()
    {
        var error = FailApply(o => o.AddFunc("other", _ => "").AddFallback("stand", _ => ""));

        error.Message.Should().Contain("'stand'").And.Contain("Fix: ").And.EndWith("#fallback-unknown");
        _host.Options.Registry.TryGet("other", out _).Should().BeFalse();
    }

    [Fact]
    public void Two_fallbacks_conflict_in_the_same_error_as_other_names()
    {
        _host.Options.AddFunc("a", _ => null).AddFallback("a", _ => "1");

        var error = FailApply(o => o
            .AddFunc("a", _ => "")
            .AddFallback("a", _ => "2")
            .AddFunc("b", _ => null).AddFallback("b", _ => "3").AddFallback("b", _ => "4"));

        const string owner = "AddFallback in DragoAnt.Configuration.Expressions.Tests";
        error.Message.Should().Contain("'a' is used by AddFunc")
            .And.Contain($"fallback 'a' is used by {owner} and {owner}")
            .And.Contain($"fallback 'b' is used by {owner} and {owner}")
            .And.EndWith("#name-conflict");
        _host.Evaluate("~{a}").Should().Be("1");
    }

    [Fact]
    public void A_schema_and_a_rename_change_the_fallback_with_its_function()
    {
        _host.Options
            .WithSchema("co", x => x
                .AddFunc("stand", _ => null).AddFallback("stand", _ => "direct")
                .AddExtension<ContosoExtension>(c => c.AddFunc("d", _ => null).AddFallback("d", _ => "extension")))
            .Rename("old", "new", x => x.AddFallback("old", _ => "renamed").AddFunc("old", _ => null))
            .AddFunc("stand", _ => null);

        _host.Evaluate("~{co:stand} ~{co:d} ~{new} ~{stand ?? text}").Should().Be("direct extension renamed text");
    }

    [Fact]
    public void A_rename_needs_the_function_inside()
    {
        _host.Options.AddFunc("a", _ => null);

        FailApply(o => o.Rename("a", "b", x => x.AddFallback("a", _ => ""))).Message.Should().EndWith("#rename");
    }

    [Fact]
    public void A_built_in_function_can_get_a_fallback_later()
    {
        AddContoso(fallbackOnFailure: false, x => x.AddFunc("d", _ => null));

        AddContoso(fallbackOnFailure: false, x => x.AddFallback("d", ctx => ctx.Team));

        _host.Evaluate("~{d}").Should().Be("team of ");
    }

    [Fact]
    public void Another_number_of_arguments_than_the_function_is_an_error()
    {
        FailApply(o => o.AddFunc("f", (_, _) => null).AddFallback("f", (_, _, _) => null)).Message.Should()
            .Contain("'f'").And.Contain("takes 2 arguments").And.Contain("takes 1").And.EndWith("#fallback-arguments");
        FailApply(o => o.AddFuncAny("f", (_, _) => null).AddFallback("f", _ => null)).Message.Should()
            .Contain("takes 0 arguments").And.Contain("takes any number");

        _host.Options.AddFunc("f", (_, _) => null).AddFallbackAny("f", (_, all) => $"{all.Count}");
        _host.Evaluate("~{f(x)}").Should().Be("1");
    }

    [Fact]
    public void A_fallback_belongs_to_the_place_that_adds_the_function()
    {
        FailApply(o => o.AddFunc("stand", _ => null).AddExtension<ContosoExtension>(x => x.AddFallback("stand", _ => "")))
            .Message.Should().Contain("'stand'").And.Contain("Contoso").And.Contain("AddFunc in").And.EndWith("#fallback-owner");
        FailApply(o => o.AddExtension<ContosoExtension>().AddFallback("a", _ => ""))
            .Message.Should().Contain("'a'").And.EndWith("#fallback-owner");
    }

    [Theory]
    [InlineData("a b", "#bad-name")]
    [InlineData("config", "#reserved-name")]
    public void The_name_of_a_fallback_is_checked(string name, string anchor)
    {
        var add = () => _host.Options.AddFallback(name, _ => "");

        add.Should().Throw<Exception>().Which.Message.Should().EndWith(anchor);
    }

    [Fact]
    public void An_extension_that_was_not_added_cannot_add_a_fallback()
    {
        var add = () => new ContosoExtension().AddFallback("a", _ => "");

        add.Should().Throw<ExpressionException>().Which.Message.Should().EndWith("#extension-not-added");
    }

    [Fact]
    public void A_call_that_throws_adds_no_fallback_and_changes_no_setting()
    {
        ContosoExtension? extension = null;
        AddContoso(fallbackOnFailure: false, x =>
        {
            extension = x;
            x.AddFunc("d", _ => null);
        });

        var add = () => Apply(o => o
            .AddExtension<ContosoExtension>(x =>
            {
                x.FallbackOnFailure = true;
                x.AddFallback("d", _ => "code");
                throw new TimeoutException();
            }));

        add.Should().Throw<TimeoutException>();
        extension!.FallbackOnFailure.Should().BeFalse();
        _host.Evaluate("~{d ?? text}").Should().Be("text");
    }

    [Fact]
    public void Verify_runs_no_fallback()
    {
        _host.Settings = new(ExpressionMode.Verify, "Production");
        _host.Options.AddFunc("stand", _ => $"{++_runs}").AddFallback("stand", _ => $"{++_fallbackRuns}");

        _host.Fail("~{stand}").Message.Should().Contain("is not allowed");

        (_runs + _fallbackRuns).Should().Be(0);
    }

    [Fact]
    public void A_configuration_uses_the_fallback()
    {
        var root = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Db", "~{stand}")])
            .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => null).AddFallback("stand", _ => "code"))
            .Build();

        root["Db"].Should().Be("code");
    }

    private static string WaitForTheLimit(ExpressionContext context)
    {
        context.CancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
        context.CancellationToken.ThrowIfCancellationRequested();
        return "done";
    }

    private void Apply(Action<ExpressionOptions> configure) => _host.Options.Apply(configure);

    private ExpressionException FailApply(Action<ExpressionOptions> configure)
    {
        var apply = () => Apply(configure);
        return apply.Should().Throw<ExpressionException>().Which;
    }

    private void AddLocked(bool hasFallbackInCode) => AddContoso(fallbackOnFailure: true, x =>
    {
        x.AddFunc("pwd", _ => ++_runs == 1 ? throw new InvalidDataException() : "real");
        if (hasFallbackInCode)
            x.AddFallback("pwd", _ => null);
    });

    private void AddContoso(bool fallbackOnFailure, Action<ContosoExtension> configure) =>
        _host.Options.AddExtension<ContosoExtension>(x =>
        {
            x.FallbackOnFailure = fallbackOnFailure;
            configure(x);
        });
}
