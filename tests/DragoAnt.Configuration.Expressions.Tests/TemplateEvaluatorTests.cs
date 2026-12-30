using DragoAnt.Configuration.Expressions.Evaluation;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class TemplateEvaluatorTests
{
    private const int NormalStack = 1024 * 1024;

    private readonly EvaluatorHost _host = new();

    public TemplateEvaluatorTests() => _host.Options
        .AddFunc("none", _ => null)
        .AddFunc("empty", _ => "")
        .AddFunc("f", (_, text) => $"<{text}>")
        .AddFunc("join", (_, left, right) => $"{left}+{right}");

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a~{f(x)}b~{f('y,z')}", "a<x>b<y,z>")]
    [InlineData("~{join(a-~{f(b)}, ~{f(c)})}", "a-<b>+<c>")]
    [InlineData("~{prefix($)}~{x}${f(y)}", "~{x}<y>")]
    [InlineData("a~{{b", "a~{b")]
    public void Expressions_are_replaced(string text, string expected) => _host.Evaluate(text).Should().Be(expected);

    [Fact]
    public void A_result_is_not_scanned_again()
    {
        _host.Options.AddFunc("raw", _ => "~{x}");

        _host.Evaluate("~{raw}").Should().Be("~{x}");
        _host.Evaluate("~{f(~{raw})}").Should().Be("<~{x}>");
    }

    [Fact]
    public void A_missing_value_is_an_error()
    {
        _host.Options.AddFunc("stand", _ => null).AddFunc("stop", ctx => throw ctx.NoValue());

        var error = _host.Fail("r-~{stand}");

        error.Keys.Should().Equal("Main");
        error.Message.Should().StartWith("Main: ~{stand} has no value").And
            .Contain("test.json").And.Contain("Fix: ").And
            .Contain("Docs: https://dragoant.github.io/Configuration/errors/#");
        _host.Fail("~{stop}").Message.Should().StartWith("Main: ~{stop} has no value");
    }

    [Theory]
    [InlineData("~{none ?? dev}", "dev")]
    [InlineData("~{none ?? ~{f(x)}}", "<x>")]
    [InlineData("~{none ?? ''}", "")]
    [InlineData("~{empty ?? dev}", "")]
    [InlineData("~{f(~{none ?? y})}", "<y>")]
    public void The_fallback_is_used_only_without_a_value(string text, string expected) =>
        _host.Evaluate(text).Should().Be(expected);

    [Fact]
    public void An_unused_fallback_is_not_evaluated()
    {
        var runs = 0;
        _host.Options.AddFunc("count", _ => $"{++runs}");

        _host.Evaluate("~{f(x) ?? ~{count}}").Should().Be("<x>");

        runs.Should().Be(0);
    }

    [Fact]
    public void A_missing_value_inside_an_argument_is_not_hidden_by_the_outer_fallback() =>
        _host.Fail("~{f(~{none}) ?? hunter2}").Message.Should()
            .StartWith("Main: ~{none} has no value").And.NotContain("hunter2");

    [Fact]
    public void A_missing_value_hides_quoted_arguments_and_the_fallback()
    {
        _host.Options.AddFunc("look", (_, _) => null);

        _host.Fail("~{f(~{look('hunter2')})}").Message.Should().Contain("~{look(***)}").And.NotContain("hunter2");
    }

    [Theory]
    [InlineData("~{fail}")]
    [InlineData("~{fail ?? x}")]
    public void An_exception_shows_only_its_type(string text)
    {
        _host.Options.AddFunc("fail", _ => throw new TimeZoneNotFoundException("hunter2", new InvalidDataException("hunter2")));

        var error = _host.Fail(text);

        error.ToString().Should().Contain("TimeZoneNotFoundException").And.NotContain("hunter2");
        error.InnerException.Should().BeNull();
        error.Message.Should().StartWith("Main: ~{fail").And.Contain("test.json").And.Contain("Fix: ").And.Contain("Docs: ");
    }

    [Fact]
    public void An_error_of_the_package_inside_a_function_is_shown_for_each_key()
    {
        _host.Options.AddFunc("root", ctx => ctx.RequireContentRoot()).AddFunc("run", ctx => ctx.RunCommand("contoso-missing"));

        foreach (var key in new[] { "Main", "Other" })
        {
            var error = _host.Fail("~{root}", key);
            error.Keys.Should().Equal(key);
            error.Message.Should().StartWith($"{key}: ~{{root}}").And
                .Contain("the content root is not set").And.Contain("test.json").And.EndWith("#content-root");
        }

        _host.Fail("~{run}").Message.Should().Contain("'contoso-missing'");
    }

    [Theory]
    [InlineData("ab~{x9}cd", 2)]
    [InlineData("ab~{x9 ?? c}", 2)]
    [InlineData("~{f(~{x9})}", 4)]
    [InlineData("~{none ?? ~{x9}}", 10)]
    [InlineData("a~{f(b) | x9}", 10)]
    [InlineData("~{x9", 0)]
    [InlineData("a~{f('x9)}", 1)]
    public void Unknown_or_wrong_text_shows_only_its_position(string text, int position)
    {
        var error = _host.Fail(text);

        error.Keys.Should().Equal("Main");
        error.Message.Should().StartWith("Main: ").And.Contain($"position {position}").And
            .Contain("test.json").And.Contain("Fix: ").And.Contain("Docs: ").And.NotContain("x9");
    }

    [Theory]
    [InlineData("~{stand ?? ~{tikcet}}", "position 11")]
    [InlineData("~{stand}~{tikcet}", "position 8")]
    [InlineData("~{stand ?? ~{stand | tikcet}}", "position 21")]
    [InlineData("~{stand ?? ~{none ?? ~{f(~{tikcet})}}}", "position 25")]
    [InlineData("~{stand ?? ~{join(a)}}", "takes 2")]
    [InlineData("~{f(~{stand}) ?? ~{join(tikcet, ~{none(a)})}}", "takes 0")]
    [InlineData("~{join(~{stand}, ~{tikcet})}", "position 17")]
    public void A_mistake_anywhere_in_the_value_is_found_before_a_function_runs(string text, string shown)
    {
        var runs = 0;
        _host.Options.AddFunc("stand", _ => $"{++runs}");

        _host.Fail(text).Message.Should().StartWith("Main: ").And.Contain(shown).And.NotContain("tikcet");

        runs.Should().Be(0);
    }

    [Theory]
    [InlineData("arg")]
    [InlineData("preset")]
    public void Reserved_names_without_a_function_are_unknown(string name) =>
        _host.Fail($"~{{{name}(a)}}").Message.Should().Contain("position 0");

    [Theory]
    [InlineData("~{join(a)}", "~{join(a)}", 2)]
    [InlineData("~{none(a, b)}", "~{none(a, b)}", 0)]
    [InlineData("~{config}", "~{config}", 1)]
    [InlineData("~{var()}", "~{var}", 1)]
    [InlineData("~{join(~{x9})}", "position 0", 2)]
    public void A_wrong_number_of_arguments_is_an_error(string text, string shown, int expected) =>
        _host.Fail(text).Message.Should().Contain(shown).And.Contain($"takes {expected}").And.NotContain("x9");

    [Theory]
    [InlineData("~{none ?? a;b | conn}", "\"a;b\"")]
    [InlineData("~{f(a;b) | conn}", "\"<a;b>\"")]
    [InlineData("~{f(~{none ?? a/b | url})}", "<a%2Fb>")]
    public void A_format_runs_after_the_fallback(string text, string expected) => _host.Evaluate(text).Should().Be(expected);

    [Fact]
    public void An_exception_of_a_format_shows_only_its_type()
    {
        _host.Options.AddFormat("bad", value => throw new InvalidDataException(value));

        var error = _host.Fail("~{f(a) ?? hunter2 | bad}");

        error.ToString().Should().Contain("InvalidDataException").And.NotContain("hunter2").And.NotContain("<a>");
        error.InnerException.Should().BeNull();
    }

    [Fact]
    public void Config_reads_another_key_with_its_expressions_replaced()
    {
        _host.Values["Vars:Domain"] = "~{f(x)}.contoso";

        _host.Evaluate("https://~{config(vars:domain)}/").Should().Be("https://<x>.contoso/");
        _host.Evaluate("~{config(~{none ?? Vars:Domain})}").Should().Be("<x>.contoso");
        _host.Evaluate("~{config(Missing) ?? y}").Should().Be("y");
        _host.Fail("~{config(Missing)}").Message.Should().StartWith("Main: ~{config(Missing)} has no value").And
            .Contain("Fix: add Missing ");
    }

    [Fact]
    public void Config_is_not_kept()
    {
        _host.Values["A"] = "1";
        _host.Evaluate("~{config(A)}").Should().Be("1");

        _host.Values["A"] = "2";

        _host.Evaluate("~{config(A)}").Should().Be("2");
    }

    [Fact]
    public void The_keys_that_config_read_are_known()
    {
        _host.Values["A"] = "~{config(B)}";
        _host.Values["B"] = "1";
        _host.Evaluator.ReferencedKeys.Should().BeEmpty();

        _host.Evaluate("~{config(A)}~{config(a)}~{config(C) ?? x}");

        _host.Evaluator.ReferencedKeys.Should().BeEquivalentTo("A", "B", "C");
    }

    [Fact]
    public void An_error_in_a_key_that_config_reads_has_only_that_key()
    {
        _host.Values["B"] = "~{none}";

        var error = _host.Fail("~{config(B) ?? x}", "A");

        error.Keys.Should().Equal("B");
        error.Message.Should().StartWith("B: ~{none} has no value");
    }

    [Theory]
    [InlineData("~{none}")]
    [InlineData("~{x9}")]
    [InlineData("~{f(")]
    [InlineData("~{f(a, b)}")]
    [InlineData("~{config(A)}")]
    [InlineData("~{config(~{secret})}")]
    public void An_error_behind_a_computed_key_does_not_show_that_key(string target)
    {
        _host.Options.AddFunc("secret", _ => "hunter2");
        _host.Values["A"] = "r-~{config(~{secret}) ?? x}";
        _host.Values["hunter2"] = target;

        var error = _host.FailKey("A");

        error.Keys.Should().Equal("A");
        error.ToString().Should().NotContain("hunter2");
        error.Message.Should().StartWith("A: ~{config(~{secret}) ?? ***} ").And
            .Contain("Source: test.json").And.Contain("Fix: read that key directly to see its error").And
            .Contain("cycle").And.EndWith("#computed-key");
    }

    [Fact]
    public void A_cycle_through_a_computed_key_does_not_show_what_was_computed()
    {
        _host.Options.AddFunc("secret", _ => "hunter2");
        _host.Values["A"] = "~{config(~{secret})}";
        _host.Values["hunter2"] = "~{config(A)}";

        var error = _host.FailKey("hunter2");

        error.Keys.Should().Equal("A");
        error.Message.Should().StartWith("A: ~{config(~{secret})} ").And.NotContain("hunter2");
    }

    [Fact]
    public void A_cycle_is_an_error_with_the_path()
    {
        _host.Values["L1"] = "~{config(L2)}";
        _host.Values["L2"] = "~{config(L1) ?? x}";

        _host.FailKey("L1").Message.Should().Contain("cycle: L1 -> L2 -> L1.").And.Contain("Fix: ");
        _host.Fail("~{config(L1)}").Message.Should().Contain("cycle: L1 -> L2 -> L1.");
    }

    [Fact]
    public void A_cycle_ignores_letter_case()
    {
        _host.Values["Vars:Db"] = "~{config(vars:db)}";

        _host.FailKey("Vars:Db").Message.Should().Contain("cycle: Vars:Db -> Vars:Db.");
    }

    [Fact]
    public void The_same_key_twice_is_not_a_cycle()
    {
        _host.Values["A"] = "1";

        _host.Evaluate("~{config(A)}~{config(A)}").Should().Be("11");
    }

    [Fact]
    public void A_key_can_be_read_again_after_an_error()
    {
        _host.Values["A"] = "~{none}";
        _host.Fail("~{config(A)}");

        _host.Values["A"] = "~{f(x)}";

        _host.Evaluate("~{config(A)}").Should().Be("<x>");
    }

    [Fact]
    public void The_same_key_in_two_configurations_is_not_a_cycle()
    {
        var other = new EvaluatorHost();
        other.Values["A"] = "~{config(B)}";
        other.Values["B"] = "1";
        _host.Options.AddFunc("other", _ => other.EvaluateKey("A"));
        _host.Values["B"] = "~{other}";

        _host.Evaluate("~{config(B)}", "A").Should().Be("1");
    }

    [Fact]
    public void A_chain_of_config_can_have_100_keys()
    {
        AddChain(100);

        _host.EvaluateKey("K1").Should().Be("end");
    }

    [Fact]
    public void A_longer_chain_of_config_is_an_error_that_no_fallback_hides()
    {
        AddChain(101);
        _host.Options.AddFunc("read", _ => _host.EvaluateKey("K1")).AddFallback("read", _ => "x");

        foreach (var error in new[] { _host.FailKey("K1"), _host.Fail("~{read ?? y}") })
        {
            error.Keys.Should().ContainSingle();
            error.Message.Should().Contain("more than 100 keys").And.Contain("Fix: ").And.EndWith("#config-chain");
        }

        _host.FailKey("K1").Message.Should().StartWith("K100: ").And.Contain("starts at 'K1'");
    }

    // An overflow of the stack ends the process, so without the limit the whole test run ends here.
    [Theory]
    [InlineData("~{f(", ")}")]
    [InlineData("~{none ?? ", "}")]
    public void A_chain_of_100_keys_with_deep_nesting_is_an_error_and_no_overflow(string open, string close)
    {
        AddNestedChain(open, close, depth: 15);
        ExpressionException? error = null;

        RunWithStack(NormalStack, () => error = _host.FailKey("K1"));

        error!.Keys.Should().ContainSingle().Which.Should().StartWith("K");
        error.Message.Should().Contain("starts at 'K1'").And.Contain("more than 200 expressions").And
            .Contain("Fix: ").And.EndWith("#config-chain");
    }

    // Half of the stack shows that the limit leaves room for the code of the application.
    [Theory]
    [InlineData("~{f(", ")}")]
    [InlineData("~{none ?? ", "}")]
    public void A_chain_near_the_limit_of_the_nesting_works_with_half_of_the_stack(string open, string close)
    {
        AddNestedChain(open, close, depth: 1);
        string? value = null;

        RunWithStack(NormalStack / 2, () => value = _host.EvaluateKey("K1"));

        value!.Trim('<', '>').Should().Be("end");
    }

    [Fact]
    public void Verify_reports_an_expression_and_runs_nothing()
    {
        var runs = 0;
        _host.Options.AddFunc("count", _ => $"{++runs}");
        _host.Settings = new(ExpressionMode.Verify, "Production");

        var message = _host.Fail("a~{count ?? hunter2}~{f(x)}").Message;

        message.Should().StartWith("Main: ~{count ?? ***} ").And.Contain("'Production'").And.Contain("Development").And
            .Contain("LocalEnvironments").And.Contain("ExpandEverywhere").And.Contain("test.json").And
            .Contain("Fix: ").And.Contain("Docs: ").And.NotContain("hunter2");
        runs.Should().Be(0);
    }

    [Theory]
    [InlineData("ab~{x9}")]
    [InlineData("ab~{f(~{x9})}")]
    [InlineData("ab~{f(a) | x9}")]
    public void Verify_shows_only_the_position_of_unknown_text(string text)
    {
        _host.Settings = new(ExpressionMode.Verify, "Production");

        _host.Fail(text).Message.Should().Contain("position 2").And.Contain("'Production'").And.NotContain("x9");
    }

    [Fact]
    public void Verify_without_an_environment_names_the_mode()
    {
        _host.Settings = new(ExpressionMode.Verify, null);

        _host.Fail("~{f(x)}").Message.Should().Contain("ExpressionMode.Expand").And.NotContain("''");
    }

    [Theory]
    [InlineData("a~{{b", "a~{b")]
    [InlineData("~{prefix($)}a${{b~{c}", "a${b~{c}")]
    public void Verify_removes_escapes_and_directives(string text, string expected)
    {
        _host.Settings = new(ExpressionMode.Verify, "Production");

        _host.Evaluate(text).Should().Be(expected);
    }

    private void AddChain(int keys)
    {
        for (var i = 1; i < keys; i++)
            _host.Values[$"K{i}"] = $"~{{config(K{i + 1}) ?? x}}";
        _host.Values[$"K{keys}"] = "end";
    }

    private void AddNestedChain(string open, string close, int depth)
    {
        for (var i = 1; i < 100; i++)
            _host.Values[$"K{i}"] = $"{Repeat(open)}~{{config(K{i + 1})}}{Repeat(close)}";
        _host.Values["K100"] = "end";

        string Repeat(string text) => string.Concat(Enumerable.Repeat(text, depth));
    }

    private static void RunWithStack(int size, Action action)
    {
        var thread = new Thread(() => action(), size);
        thread.Start();
        thread.Join();
    }
}
