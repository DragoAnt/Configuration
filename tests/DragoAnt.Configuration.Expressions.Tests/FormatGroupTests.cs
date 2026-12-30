using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The formats of an extension, and the standard formats, which are extensions with a switch.</summary>
public sealed class FormatGroupTests
{
    private const string Here = "DragoAnt.Configuration.Expressions.Tests";

    private readonly EvaluatorHost _host = new();

    private static string[] Text => ["lower", "upper", "slug", "trim", "base64", "unbase64"];

    private static string[] Escape => ["conn", "json", "url"];

    [Fact]
    public void An_extension_brings_formats()
    {
        _host.Options.AddExtension<ShoutExtension>(x => x.AddFormat("twice", value => value + value).AddFunc("b", _ => "b"));

        _host.Evaluate("~{a | shout | twice}~{b | shout}").Should().Be("A!A!B!");
    }

    [Fact]
    public void A_format_of_an_extension_conflicts_like_any_other()
    {
        var options = new ExpressionOptions().AddFormat("shout", value => value);

        var add = () => options.AddExtension<ShoutExtension>();

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"format 'shout' is used by AddFormat in {Here} and Shout.").And
            .Contain("Rename").And.NotContain("TextFormats").And.EndWith("#name-conflict");
        options.Registry.TryGet("a", out _).Should().BeFalse();
    }

    [Fact]
    public void A_format_of_an_extension_has_a_checked_name_and_function()
    {
        var badName = () => new ExpressionOptions().AddExtension<ShoutExtension>(x => x.AddFormat("Loud", value => value));
        var noFormat = () => new ExpressionOptions().AddExtension<ShoutExtension>(x => x.AddFormat("loud", null!));
        var notAdded = () => new ShoutExtension().AddFormat("loud", value => value);

        badName.Should().Throw<ArgumentException>().Which.Message.Should().Contain("use 'loud'");
        noFormat.Should().Throw<ArgumentNullException>().WithParameterName("format");
        notAdded.Should().Throw<ExpressionException>().Which.Message.Should().EndWith("#extension-not-added");
    }

    [Fact]
    public void Rename_changes_a_format_that_is_added_inside()
    {
        _host.Options.AddFormat("shout", value => value + "?").Rename("shout", "loud", x => x.AddExtension<ShoutExtension>());

        _host.Evaluate("~{a | shout}~{a | loud}").Should().Be("a?A!");
    }

    [Fact]
    public void Rename_changes_a_function_and_a_format_with_the_same_name()
    {
        _host.Options.Rename("up", "high", x => x.AddFunc("up", _ => "a").AddFormat("up", value => value + "+"));

        _host.Evaluate("~{high | high}").Should().Be("a+");
        _host.Options.Registry.TryGetFormat("up", out _).Should().BeFalse();
    }

    [Fact]
    public void Rename_of_an_unknown_name_lists_functions_and_formats()
    {
        var rename = () => new ExpressionOptions().Rename("zz", "b", x => x.AddExtension<ShoutExtension>());

        rename.Should().Throw<ExpressionException>().Which.Message.Should().Contain("Names added inside: a, shout.");
    }

    [Fact]
    public void An_extension_in_two_schemas_needs_a_new_name_for_its_format()
    {
        var both = () => new ExpressionOptions().Apply(o => o
            .WithSchema("x", x => x.AddExtension<ShoutExtension>())
            .WithSchema("y", y => y.AddExtension<ShoutExtension>()));
        both.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("format 'shout' is used by Shout (schema x) and Shout (schema y)").And.Contain("Rename");

        _host.Options
            .WithSchema("x", x => x.AddExtension<ShoutExtension>())
            .WithSchema("y", y => y.Rename("shout", "loud", z => z.AddExtension<ShoutExtension>()));

        _host.Evaluate("~{x:a | shout}~{y:a | loud}").Should().Be("A!A!");
    }

    [Fact]
    public void Both_groups_are_on_by_default()
    {
        _host.Options.UseTextFormats.Should().BeTrue();
        _host.Options.UseEscapeFormats.Should().BeTrue();
        Known(_host.Options).Should().Equal([.. Escape, .. Text]);
    }

    [Fact]
    public void Each_switch_removes_its_own_group()
    {
        Known(new ExpressionOptions { UseTextFormats = false }).Should().Equal(Escape);
        Known(new ExpressionOptions { UseEscapeFormats = false }).Should().Equal(Text);
        Known(new ExpressionOptions { UseTextFormats = false, UseEscapeFormats = false }).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_own_format_takes_the_name_of_a_group_that_is_off_in_any_order(bool switchFirst)
    {
        _host.Options.AddFunc("name", _ => "New Api").Apply(o =>
        {
            if (switchFirst)
                o.UseTextFormats = false;
            o.AddFormat("slug", value => value.Replace(' ', '_'));
            o.UseTextFormats = false;
        });

        _host.Evaluate("~{name | slug}").Should().Be("New_Api");
    }

    [Theory]
    [InlineData("slug", "TextFormats", "EscapeFormats")]
    [InlineData("conn", "EscapeFormats", "TextFormats")]
    public void A_conflict_with_a_standard_format_names_its_switch(string name, string group, string other)
    {
        var add = () => new ExpressionOptions().AddFormat(name, value => value);

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"format '{name}' is used by {group} and AddFormat in {Here}.").And
            .Contain("give a format another name").And.Contain($"o.Use{group} = false").And.NotContain(other);
    }

    [Fact]
    public void A_format_that_is_switched_off_says_so()
    {
        _host.Options.UseTextFormats = false;
        _host.Options.AddFunc("name", _ => "a").AddFormat("shout", value => value);

        _host.Fail("~{name | slug}").Message.Should()
            .StartWith("Main: the format 'slug' at position 9 is switched off.").And
            .Contain("o.UseTextFormats = false").And.EndWith("#unknown-format");
        _host.Fail("~{name | snug}").Message.Should()
            .Contain("the format at position 9 is unknown.").And.Contain("use conn, json, url, shout, or add").And
            .NotContain("snug").And.NotContain("slug");
    }

    [Fact]
    public void Without_any_format_the_error_lists_none()
    {
        _host.Options.UseTextFormats = _host.Options.UseEscapeFormats = false;
        _host.Options.AddFunc("name", _ => "a");

        _host.Fail("~{name | snug}").Message.Should().Contain("is unknown. Source: test.json. Fix: add the format with o.AddFormat");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_second_call_switches_a_group_for_all_values(bool hasManager)
    {
        IConfigurationBuilder builder = hasManager ? new ConfigurationManager() : new ConfigurationBuilder();
        builder.AddInMemoryCollection([new("A", "~{name | slug}"), new("B", "~{name | url}")]);
        builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("name", _ => "a b"));

        builder.AddExpressions(ExpressionMode.Expand, o => o.UseTextFormats = false);
        var off = builder.Build();
        var read = () => off["A"];
        read.Should().Throw<ExpressionException>().Which.Message.Should().Contain("is switched off");
        off["B"].Should().Be("a%20b");

        builder.AddExpressions(ExpressionMode.Expand, _ => { });
        ((Func<string?>)(() => builder.Build()["A"])).Should().Throw<ExpressionException>("a call without the line changes nothing");

        builder.AddExpressions(ExpressionMode.Expand, o => o.UseTextFormats = true);
        builder.Build()["A"].Should().Be("a-b");
    }

    [Fact]
    public void A_group_that_comes_back_conflicts_with_an_own_format()
    {
        var options = new ExpressionOptions();
        options.Apply(o =>
        {
            o.UseTextFormats = false;
            o.AddFormat("slug", value => value + "!");
        });

        var add = () => options.Apply(o => o.UseTextFormats = true);

        add.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"format 'slug' is used by TextFormats and AddFormat in {Here}").And.NotContain("'lower'");
        options.UseTextFormats.Should().BeFalse();
        options.Registry.TryGetFormat("slug", out var format).Should().BeTrue();
        format!("a").Should().Be("a!");
    }

    private static IEnumerable<string> Known(ExpressionOptions options) =>
        Escape.Concat(Text).Where(name => options.Registry.TryGetFormat(name, out _));

    private sealed class ShoutExtension : ExpressionExtension<ExpressionContext>
    {
        protected override ExpressionContext CreateContext(ExpressionContext context) => context;

        protected internal override void AddBuiltIns() =>
            AddFunc("a", _ => "a").AddFormat("shout", value => value.ToUpperInvariant() + "!");
    }
}
