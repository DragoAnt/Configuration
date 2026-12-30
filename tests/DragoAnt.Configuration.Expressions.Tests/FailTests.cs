namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class FailTests
{
    private readonly EvaluatorHost _host = new();

    [Fact]
    public void The_error_shows_the_place_and_both_texts()
    {
        _host.Options.AddFunc("store", (ctx, _) => throw ctx.Fail("the contoso store is locked.", "unlock it."));

        var error = _host.Fail("a ~{store('hunter2') ?? b}", "Db");

        error.Keys.Should().Equal("Db");
        error.Message.Should().StartWith(
            "Db: ~{store(***) ?? ***} failed: the contoso store is locked. Source: test.json. Fix: unlock it. Docs: https://");
    }

    [Fact]
    public void The_error_of_an_extension_is_shown_for_each_key()
    {
        _host.Options.AddExtension<ContosoExtension>(x => x
            .AddFunc("store", ctx => throw ctx.Fail("it is locked.", "unlock it.")));

        _host.Fail("~{store}", "A").Message.Should().StartWith("A: ~{store} failed: it is locked.");
        _host.Fail("~{store}", "B").Message.Should().StartWith("B: ~{store} failed: it is locked.");
    }

    [Fact]
    public void No_value_and_fail_keep_their_meaning_inside_an_aggregate_exception()
    {
        _host.Options
            .AddFunc("none", ctx => Task.Run(() => Throw(ctx.NoValue())).Result)
            .AddFunc("nested", ctx => throw new AggregateException(new AggregateException(ctx.NoValue()), ctx.NoValue()))
            .AddFunc("store", ctx => Task.Run(() => Throw(ctx.Fail("it is locked.", "unlock it."))).Result);

        _host.Evaluate("~{none ?? dev} ~{nested ?? dev}").Should().Be("dev dev");
        _host.Fail("~{none}").Message.Should().Contain("has no value.");
        _host.Fail("~{store ?? dev}").Message.Should().Contain("failed: it is locked.").And.Contain("Fix: unlock it.");

        static string Throw(Exception error) => throw error;
    }

    [Fact]
    public void Another_failure_beside_no_value_is_still_a_failure()
    {
        _host.Options
            .AddFunc("both", ctx => throw new AggregateException(ctx.NoValue(), new InvalidDataException("hunter2")))
            .AddFunc("store", ctx => throw new AggregateException(ctx.NoValue(), ctx.Fail("it is locked.", "unlock it.")));

        _host.Fail("~{both ?? dev}").Message.Should().Contain("failed with AggregateException").And.NotContain("hunter2");
        _host.Fail("~{store ?? dev}").Message.Should().Contain("failed: it is locked.");
    }

    [Theory]
    [InlineData("", "fix")]
    [InlineData("problem", " ")]
    public void Both_texts_are_needed(string problem, string fix)
    {
        var context = new ExpressionContext("root", TestContext.Current.CancellationToken);

        var fail = () => context.Fail(problem, fix);

        fail.Should().Throw<ArgumentException>();
    }
}
