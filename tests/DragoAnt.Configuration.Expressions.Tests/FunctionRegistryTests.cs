using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class FunctionRegistryTests
{
    private const string Docs = "Docs: https://dragoant.github.io/Configuration/errors/#";
    private const string Here = "DragoAnt.Configuration.Expressions.Tests";

    [Fact]
    public void All_conflicts_of_one_call_are_in_one_error()
    {
        var options = WithTwoFunctions();

        var add = () => options.AddExtension<ContosoExtension>();

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"'a' is used by AddFunc in {Here} and Contoso")
            .And.Contain($"'b' is used by AddFunc in {Here} and Contoso")
            .And.NotContain("'c'")
            .And.Contain("WithSchema")
            .And.Contain("Rename")
            .And.Contain("Fix: ")
            .And.EndWith(Docs + "name-conflict");
    }

    [Fact]
    public void A_conflict_with_a_function_or_a_format_of_the_package_says_how_to_rename_yours()
    {
        var function = () => new ExpressionOptions().AddFunc("ticket", _ => "own").AddExtension<GitExtension>();
        var format = () => new ExpressionOptions().AddFormat("slug", value => value);

        function.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("Fix: give a function another name, also with o.Rename(").And.Contain("o.WithSchema(").And.EndWith(Docs + "name-conflict");
        format.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("Fix: give a format another name, also with o.Rename(").And.Contain("o.UseTextFormats = false").And
            .EndWith(Docs + "name-conflict");
    }

    [Fact]
    public void A_call_with_a_conflict_registers_nothing()
    {
        var options = WithTwoFunctions();

        var add = () => options.AddExtension<ContosoExtension>();

        add.Should().Throw<ExpressionException>();
        Has(options, "a").Should().BeTrue();
        Has(options, "c").Should().BeFalse();
    }

    [Fact]
    public void A_schema_fixes_a_conflict()
    {
        var options = WithTwoFunctions().WithSchema("x", x => x.AddExtension<ContosoExtension>());

        foreach (var name in new[] { "a", "b", "x:a", "x:b", "x:c" })
            Has(options, name).Should().BeTrue(name);
        Entry(options, "x:c").Name.Should().Be("x:c");
    }

    [Fact]
    public void A_function_in_a_schema_has_no_short_name()
    {
        var options = WithTwoFunctions().WithSchema("x", x => x.AddExtension<ContosoExtension>());

        Has(options, "c").Should().BeFalse();
    }

    [Fact]
    public void A_conflict_names_the_schema_of_the_owner()
    {
        var options = new ExpressionOptions().WithSchema("x", x => x.AddExtension<ContosoExtension>());

        var add = () => options.WithSchema("x", x => x.AddFunc("a", _ => "1"));

        add.Should().Throw<ExpressionException>()
            .Which.Message.Should().Contain($"'x:a' is used by Contoso (schema x) and AddFunc in {Here}");
    }

    [Fact]
    public void A_schema_ends_when_its_callback_throws()
    {
        var options = new ExpressionOptions();
        var failed = () => options.WithSchema("x", _ => throw new TimeoutException());
        failed.Should().Throw<TimeoutException>();

        options.WithSchema("y", y => y.AddFunc("a", _ => "1"));

        Has(options, "y:a").Should().BeTrue();
    }

    [Fact]
    public void A_conflict_names_the_assembly_of_each_delegate()
    {
        var options = new ExpressionOptions().AddFormat("escape", Uri.EscapeDataString);

        var add = () => options.AddFormat("escape", value => value);

        var there = typeof(Uri).Assembly.GetName().Name;
        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"format 'escape' is used by AddFormat in {there} and AddFormat in {Here}");
    }

    [Fact]
    public void A_schema_inside_a_schema_is_an_error()
    {
        var options = new ExpressionOptions();

        var add = () => options.WithSchema("x", x => x.WithSchema("y", y => y.AddFunc("a", _ => "1")));

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("'y'").And.Contain("'x'").And.EndWith(Docs + "schema-in-schema");
    }

    [Fact]
    public void A_schema_ends_with_its_call()
    {
        var options = new ExpressionOptions()
            .WithSchema("x", x => x.AddFunc("a", _ => "1"))
            .WithSchema("y", y => y.AddFunc("a", _ => "2"))
            .AddFunc("a", _ => "3");

        Has(options, "x:a").Should().BeTrue();
        Has(options, "y:a").Should().BeTrue();
        Has(options, "a").Should().BeTrue();
    }

    [Fact]
    public void Rename_changes_one_name_inside()
    {
        var options = new ExpressionOptions()
            .AddFunc("a", _ => "1")
            .Rename("a", "a2", x => x.AddExtension<ContosoExtension>());

        foreach (var name in new[] { "a", "a2", "b", "c" })
            Has(options, name).Should().BeTrue(name);
        Entry(options, "a2").Name.Should().Be("a2");
        Entry(options, "a2").Owner.Should().Be("Contoso");
    }

    [Fact]
    public void Rename_of_a_name_that_is_not_inside_lists_the_names_that_are()
    {
        var options = new ExpressionOptions().AddFunc("outside", _ => "1");

        var rename = () => options.Rename("outside", "zz", x => x.AddExtension<ContosoExtension>());

        rename.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("'outside'").And.Contain("a, b, c").And.EndWith(Docs + "rename");
        Has(options, "a").Should().BeFalse();
    }

    [Theory]
    [InlineData("prefix")]
    [InlineData("config")]
    [InlineData("var")]
    [InlineData("arg")]
    [InlineData("preset")]
    public void A_reserved_name_is_an_error(string name)
    {
        var add = () => new ExpressionOptions().AddFunc(name, _ => "1");

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"'{name}'").And.Contain("Fix: ").And.EndWith(Docs + "reserved-name");
    }

    [Fact]
    public void Rename_to_a_reserved_name_is_an_error()
    {
        var rename = () => new ExpressionOptions().Rename("a", "config", x => x.AddFunc("a", _ => "1"));

        rename.Should().Throw<ExpressionException>().Which.Message.Should().Contain("'config'");
    }

    [Theory]
    [InlineData("a", "a1", "1pass", "aws-secret", "a-b-3")]
    public void Letters_digits_and_single_hyphens_are_a_good_name(params string[] names)
    {
        foreach (var name in names)
        {
            var options = new ExpressionOptions().AddFormat(name, value => value)
                .WithSchema(name, x => x.AddFunc(name, _ => "1"));

            Has(options, $"{name}:{name}").Should().BeTrue(name);
        }
    }

    [Theory]
    [InlineData("a b", "use 'a-b'")]
    [InlineData("a:b", "use 'a-b'")]
    [InlineData("short_name", "use 'short-name'")]
    [InlineData("shortName", "use 'short-name'")]
    [InlineData("Slug", "use 'slug'")]
    [InlineData("JSON", "use 'json'")]
    [InlineData("-a", "use 'a'")]
    [InlineData("a-", "use 'a'")]
    [InlineData("a--b", "use 'a-b'")]
    [InlineData("Größe 2", "use 'gr-e-2'")]
    [InlineData("Config", "such as 'short-name'")]
    [InlineData("-", "such as 'short-name'")]
    [InlineData("", "such as 'short-name'")]
    [InlineData("é", "such as 'short-name'")]
    public void A_bad_name_is_rejected_everywhere_with_a_good_one(string name, string fix)
    {
        var options = new ExpressionOptions();
        Action[] calls =
        [
            () => options.AddFunc(name, _ => "1"),
            () => options.AddFormat(name, value => value),
            () => options.WithSchema(name, x => x.AddFunc("a", _ => "1")),
            () => options.Rename("a", name, x => x.AddFunc("a", _ => "1")),
            () => options.AddExtension<ContosoExtension>(x => x.AddFunc(name, _ => "1")),
        ];

        foreach (var call in calls)
        {
            call.Should().Throw<ArgumentException>().Which.Message.Should()
                .StartWith($"'{name}' is not a valid name. {Names.Rule} Fix: ").And.Contain(fix).And.EndWith(Docs + "bad-name");
        }

        Has(options, "a").Should().BeFalse();
    }

    [Fact]
    public void An_added_format_is_found_and_cannot_be_added_again()
    {
        var options = new ExpressionOptions().AddFormat("shout", value => value.ToUpperInvariant());

        var add = () => options.AddFormat("shout", value => value);

        add.Should().Throw<ExpressionException>();
        options.Registry.TryGetFormat("shout", out var format).Should().BeTrue();
        format!("abc-50").Should().Be("ABC-50");
    }

    [Fact]
    public void A_format_keeps_its_name_inside_a_schema()
    {
        var options = new ExpressionOptions().WithSchema("x", x => x.AddFormat("shout", value => value));

        options.Registry.TryGetFormat("shout", out _).Should().BeTrue();
    }

    [Fact]
    public void A_callback_that_throws_registers_nothing()
    {
        var options = new ExpressionOptions();

        var add = () => options.WithSchema("x", x =>
        {
            x.AddFunc("a", _ => "1").AddFormat("shout", value => value);
            throw new TimeoutException();
        });

        add.Should().Throw<TimeoutException>();
        Has(options, "x:a").Should().BeFalse();
        options.Registry.TryGetFormat("shout", out _).Should().BeFalse();
        options.AddFunc("a", _ => "1");
        Has(options, "a").Should().BeTrue();
        Has(options, "x:a").Should().BeFalse();
    }

    [Fact]
    public void A_failed_inner_call_that_the_callback_catches_adds_nothing()
    {
        var options = new ExpressionOptions().WithSchema("x", x =>
        {
            var inner = () => x.Rename("zz", "b", y => y.AddFunc("a", _ => "1"));
            inner.Should().Throw<ExpressionException>();
            x.AddFunc("c", _ => "3");
        });

        Has(options, "x:a").Should().BeFalse();
        Has(options, "x:c").Should().BeTrue();
    }

    private static ExpressionOptions WithTwoFunctions() =>
        new ExpressionOptions().AddFunc("a", _ => "1").AddFunc("b", _ => "2");

    private static bool Has(ExpressionOptions options, string name) => options.Registry.TryGet(name, out _);

    private static FunctionEntry Entry(ExpressionOptions options, string name)
    {
        options.Registry.TryGet(name, out var entry).Should().BeTrue(name);
        return entry!;
    }
}
