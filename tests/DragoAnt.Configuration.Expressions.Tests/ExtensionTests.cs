namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class ExtensionTests
{
    [Fact]
    public void A_second_add_of_an_extension_adds_functions_to_the_same_instance()
    {
        List<ContosoExtension> seen = [];

        var options = new ExpressionOptions()
            .AddExtension<ContosoExtension>(seen.Add)
            .AddExtension<ContosoExtension>(x =>
            {
                seen.Add(x);
                x.AddFunc("d", _ => "D");
            });

        seen[1].Should().BeSameAs(seen[0]);
        seen[0].BuiltInRuns.Should().Be(1);
        Call(options, "d").Should().Be("D");
    }

    [Fact]
    public void The_same_function_in_two_adds_of_an_extension_is_a_conflict()
    {
        var options = new ExpressionOptions().AddExtension<ContosoExtension>(x => x.AddFunc("d", _ => "1"));

        var add = () => options.AddExtension<ContosoExtension>(x => x.AddFunc("d", _ => "2"));

        add.Should().Throw<ExpressionException>()
            .Which.Message.Should().Contain("'d' is used by Contoso and Contoso");
        Call(options, "d").Should().Be("1");
    }

    [Fact]
    public void Each_schema_has_its_own_instance()
    {
        List<ContosoExtension> seen = [];

        new ExpressionOptions()
            .AddExtension<ContosoExtension>(seen.Add)
            .WithSchema("x", x => x.AddExtension<ContosoExtension>(seen.Add))
            .WithSchema("x", x => x.AddExtension<ContosoExtension>(seen.Add));

        seen[1].Should().NotBeSameAs(seen[0]);
        seen[2].Should().BeSameAs(seen[1]);
        seen[1].BuiltInRuns.Should().Be(1);
    }

    [Fact]
    public void A_failed_add_keeps_no_instance()
    {
        var options = new ExpressionOptions();
        ContosoExtension? failed = null;
        var add = () => options.AddExtension<ContosoExtension>(x =>
        {
            failed = x;
            throw new TimeoutException();
        });
        add.Should().Throw<TimeoutException>();
        options.Registry.TryGet("a", out _).Should().BeFalse();

        ContosoExtension? next = null;
        options.AddExtension<ContosoExtension>(x => next = x);

        next.Should().NotBeSameAs(failed);
        Call(options, "a").Should().Be("A");
    }

    [Fact]
    public void A_conflict_keeps_no_instance()
    {
        var options = new ExpressionOptions().AddFunc("a", _ => "1");
        var add = () => options.AddExtension<ContosoExtension>();
        add.Should().Throw<ExpressionException>();

        var again = () => options.AddExtension<ContosoExtension>();

        again.Should().Throw<ExpressionException>().Which.Message.Should().Contain("'a'");
    }

    [Fact]
    public void Extension_functions_get_their_context_and_arguments()
    {
        var options = new ExpressionOptions().AddExtension<ContosoExtension>(x => x
            .AddFunc("zero", ctx => ctx.Team)
            .AddFunc("one", (ctx, first) => $"{ctx.Team}: {first}")
            .AddFunc("two", (ctx, first, second) => $"{first}{second}")
            .AddFunc("three", (ctx, first, second, third) => $"{first}{second}{third}")
            .AddFuncAny("any", (ctx, all) => $"{ctx.Team}: {string.Join('+', all)}"));

        Call(options, "zero").Should().Be("team of root");
        Call(options, "one", "1").Should().Be("team of root: 1");
        Call(options, "two", "1", "2").Should().Be("12");
        Call(options, "three", "1", "2", "3").Should().Be("123");
        Call(options, "any", "1", "2", "3", "4").Should().Be("team of root: 1+2+3+4");
        ArgumentCounts(options).Should().Equal(0, 1, 2, 3, null);
    }

    [Fact]
    public void Functions_of_the_options_get_the_context_and_arguments()
    {
        var options = new ExpressionOptions()
            .AddFunc("zero", ctx => ctx.ContentRoot)
            .AddFunc("one", (ctx, first) => $"{ctx.ContentRoot} {first}")
            .AddFunc("two", (ctx, first, second) => $"{first}{second}")
            .AddFunc("three", (ctx, first, second, third) => $"{first}{second}{third}")
            .AddFuncAny("any", (ctx, all) => string.Join('+', all));

        Call(options, "zero").Should().Be("root");
        Call(options, "one", "1").Should().Be("root 1");
        Call(options, "two", "1", "2").Should().Be("12");
        Call(options, "three", "1", "2", "3").Should().Be("123");
        Call(options, "any").Should().Be("");
        ArgumentCounts(options).Should().Equal(0, 1, 2, 3, null);
        foreach (var name in new[] { "zero", "one", "two", "three", "any" })
        {
            options.Registry.TryGet(name, out var entry);
            entry!.Owner.Should().Be("AddFunc in DragoAnt.Configuration.Expressions.Tests", name);
        }
    }

    [Fact]
    public void Functions_of_one_extension_share_a_key()
    {
        var options = new ExpressionOptions()
            .AddExtension<ContosoExtension>()
            .AddFunc("d", _ => "D")
            .AddFunc("e", _ => "E");

        Key(options, "a").Should().BeSameAs(Key(options, "c"));
        Key(options, "d").Should().NotBeSameAs(Key(options, "a"));
        Key(options, "d").Should().NotBeSameAs(Key(options, "e"));
    }

    [Fact]
    public void An_extension_that_was_not_added_cannot_register()
    {
        var add = () => new ContosoExtension().AddFunc("a", _ => "1");

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("AddExtension").And.Contain("Fix: ");
    }

    [Fact]
    public void An_instance_kept_from_a_schema_cannot_register_later()
    {
        ContosoExtension? kept = null;
        var options = new ExpressionOptions()
            .WithSchema("x", x => x.AddExtension<ContosoExtension>(e => kept = e));

        var add = () => kept!.AddFunc("d", _ => "D");

        add.Should().Throw<ExpressionException>().Which.Message.Should().EndWith("#extension-not-added");
        options.Registry.TryGet("d", out _).Should().BeFalse();
    }

    [Fact]
    public void An_instance_kept_from_a_failed_call_cannot_register_later()
    {
        var options = new ExpressionOptions();
        ContosoExtension? kept = null;
        var failed = () => options.AddExtension<ContosoExtension>(e =>
        {
            kept = e;
            throw new TimeoutException();
        });
        failed.Should().Throw<TimeoutException>();

        var add = () => kept!.AddFunc("d", _ => "D");

        add.Should().Throw<ExpressionException>().Which.Message.Should().EndWith("#extension-not-added");
        options.Registry.TryGet("d", out _).Should().BeFalse();
    }

    [Fact]
    public void An_extension_still_registers_after_it_was_added_inside_its_own_callback()
    {
        var options = new ExpressionOptions();

        options.AddExtension<ContosoExtension>(outer =>
        {
            options.AddExtension<ContosoExtension>(inner => inner.AddFunc("d", _ => "D"));
            outer.AddFunc("e", _ => "E");
        });

        Call(options, "d").Should().Be("D");
        Call(options, "e").Should().Be("E");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_missing_content_root_is_an_error_with_the_fix(string? root)
    {
        var require = () => new ExpressionContext(root, TestContext.Current.CancellationToken).RequireContentRoot();

        var error = require.Should().Throw<ExpressionException>().Which;
        error.Keys.Should().BeEmpty();
        error.Message.Should().Contain("the content root is not set").And.Contain("Fix: ").And
            .EndWith("Docs: https://dragoant.github.io/Configuration/errors/#content-root");
    }

    [Fact]
    public void The_context_has_the_content_root()
    {
        var context = new ExpressionContext("root", TestContext.Current.CancellationToken);

        context.RequireContentRoot().Should().Be("root");
    }

    [Fact]
    public void The_context_does_not_tell_the_key() =>
        typeof(ExpressionContext).GetProperties().Select(property => property.Name)
            .Should().BeEquivalentTo("ContentRoot", "CancellationToken");

    [Fact]
    public void No_value_is_an_exception_of_its_own_type() =>
        Context().NoValue().Should().BeOfType<NoValueException>();

    [Fact]
    public void The_defaults_are_development_and_thirty_seconds()
    {
        var options = new ExpressionOptions();

        options.LocalEnvironments.Should().Equal("Development");
        options.LocalEnvironments.Contains("development").Should().BeTrue();
        options.FunctionTimeout.Should().Be(TimeSpan.FromSeconds(30));
        options.ContentRoot.Should().BeNull();
        options.ExpandsEverywhere.Should().BeFalse();
        options.ExpandEverywhere().ExpandsEverywhere.Should().BeTrue();
    }

    private static ExpressionContext Context() => new("root", TestContext.Current.CancellationToken);

    private static string? Call(ExpressionOptions options, string name, params string[] arguments)
    {
        options.Registry.TryGet(name, out var entry).Should().BeTrue(name);
        return entry!.Invoke(Context(), arguments);
    }

    private static object Key(ExpressionOptions options, string name)
    {
        options.Registry.TryGet(name, out var entry).Should().BeTrue(name);
        return entry!.ExtensionKey;
    }

    private static IEnumerable<int?> ArgumentCounts(ExpressionOptions options) =>
        new[] { "zero", "one", "two", "three", "any" }.Select(name =>
        {
            options.Registry.TryGet(name, out var entry);
            return entry!.ArgumentCount;
        });
}
