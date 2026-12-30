namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class FormatChainTests
{
    private const string Secret = "hunter2";

    private readonly EvaluatorHost _host = new();

    public FormatChainTests() => _host.Options
        .AddFunc("none", _ => null)
        .AddFunc("f", (_, text) => $"<{text}>")
        .AddFunc("ticket", _ => "ABC-50;x");

    [Theory]
    [InlineData("~{ticket | lower | conn}", "\"abc-50;x\"")]
    [InlineData("~{ticket|url|lower}", "abc-50%3bx")]
    [InlineData("~{ticket | lower | url}", "abc-50%3Bx")]
    [InlineData("~{ticket | base64 | unbase64 | slug}", "abc-50-x")]
    [InlineData("~{none ?? A;B | lower | conn}", "\"a;b\"")]
    [InlineData("~{f(~{ticket | lower | slug}) | upper | trim}", "<ABC-50-X>")]
    public void Formats_run_from_left_to_right(string text, string expected) => _host.Evaluate(text).Should().Be(expected);

    [Fact]
    public void The_same_format_can_run_eight_times()
    {
        _host.Options.AddFormat("more", value => value + "+");

        _host.Evaluate("~{f(a) | more | more | more | more | more | more | more | more}").Should().Be("<a>++++++++");
    }

    [Theory]
    [InlineData("~{ticket | lower | x9}", 19)]
    [InlineData("~{ticket | x9 | lower}", 11)]
    [InlineData("~{ticket | x9 | x9}", 11)]
    [InlineData("~{none ?? ~{ticket | lower | x9}}", 29)]
    public void An_unknown_format_is_reported_at_its_own_position(string text, int position)
    {
        var error = _host.Fail(text);

        error.Message.Should().StartWith($"Main: the format at position {position} is unknown.")
            .And.NotContain("x9").And.EndWith("#unknown-format");
    }

    [Fact]
    public void An_unknown_format_at_the_end_is_found_before_a_function_runs()
    {
        var runs = 0;
        _host.Options.AddFunc("count", _ => $"{++runs}");

        _host.Fail("~{count | lower | x9}");

        runs.Should().Be(0);
    }

    [Fact]
    public void No_format_runs_without_a_value_or_after_a_failure()
    {
        var runs = 0;
        _host.Options
            .AddFormat("count", value => $"{++runs}{value}")
            .AddFunc("fail", _ => throw new InvalidDataException(Secret));

        _host.Fail("~{none | count | slug}").Message.Should().StartWith("Main: ~{none | count | slug} has no value.");
        _host.Fail("~{fail | count | slug}").Message.Should()
            .StartWith("Main: ~{fail | count | slug} failed with InvalidDataException.").And.NotContain(Secret);

        runs.Should().Be(0);
    }

    [Fact]
    public void Null_from_a_format_goes_through_the_next_ones()
    {
        _host.Options.AddFormat("nothing", _ => null!);

        _host.Evaluate("[~{ticket | nothing | lower | conn}]").Should().Be("[]");
    }

    [Fact]
    public void A_format_that_fails_is_named_and_the_value_is_not()
    {
        _host.Options.AddFunc("secret", _ => Secret).AddFormat("bad", value => throw new InvalidDataException(value));

        var error = _host.Fail("~{secret | trim | bad | lower}");

        error.Message.Should().StartWith(
            "Main: ~{secret | trim | bad | lower} failed in its format 'bad' with InvalidDataException.");
        error.ToString().Should().NotContain(Secret);
        error.InnerException.Should().BeNull();
    }

    [Fact]
    public void A_text_that_an_own_format_puts_into_an_error_is_not_shown()
    {
        ExpressionContext? kept = null;
        _host.Options
            .AddFunc("secret", ctx =>
            {
                kept = ctx;
                return Secret;
            })
            .AddFormat("run", value => kept!.RunCommand(value)!)
            .AddFormat("say", value => throw kept!.Fail(value, value));

        _host.Fail("~{secret | run}").ToString().Should().Contain("'run' with ExpressionException").And.NotContain(Secret);
        _host.Fail("~{secret | say}").ToString().Should().Contain("'say' with ExpressionException").And.NotContain(Secret);
    }

    [Theory]
    [InlineData("-- hunter2 --","unbase64", "is not the base64 of a UTF-8 text")]
    [InlineData("__ é __", "slug", "has no ASCII letter or digit")]
    public void A_built_in_format_that_fails_says_why_without_the_value(string value, string format, string reason)
    {
        _host.Options.AddFunc("secret", _ => value);

        var error = _host.Fail($"~{{secret | trim | {format} | lower}}");

        error.Message.Should().Contain($" failed in its format '{format}': the value {reason}.")
            .And.Contain("Fix: ").And.EndWith("#format-failed");
        error.ToString().Should().NotContain(Secret).And.NotContain("é");
        error.InnerException.Should().BeNull();
    }
}
