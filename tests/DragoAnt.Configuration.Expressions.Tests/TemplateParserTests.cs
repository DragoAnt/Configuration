using DragoAnt.Configuration.Expressions.Parsing;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class TemplateParserTests
{
    [Fact]
    public void Text_without_the_prefix_needs_no_parsing() => TemplateParser.NeedsParsing("a{b}$c").Should().BeFalse();

    [Fact]
    public void Text_with_the_prefix_needs_parsing() => TemplateParser.NeedsParsing("a~{b}").Should().BeTrue();

    [Theory]
    [InlineData("a{b}$c~", "[a{b}$c~]")]
    [InlineData("", "[]")]
    [InlineData("r-~{stand}", "[r-]<stand|||>")]
    [InlineData("~{a}~{b}", "<a|||><b|||>")]
    [InlineData("~{ a }", "<a|||>")]
    [InlineData("~{f()}", "<f|||>")]
    [InlineData("~{f( )}", "<f|||>")]
    [InlineData("~{f}", "<f|||>")]
    [InlineData("~{f('')}", "<f|'[]||>")]
    [InlineData("~{co:1pass-x}", "<co:1pass-x|||>")]
    [InlineData("~{prefix:x}", "<prefix:x|||>")]
    [InlineData("~{a ?? dev | conn}", "<a||[dev]|conn>")]
    [InlineData("~{a??dev|conn}", "<a||[dev]|conn>")]
    [InlineData("~{a | b | c}", "<a|||b,c>")]
    [InlineData("~{a|b|c|b}", "<a|||b,c,b>")]
    [InlineData("~{f(~{a | b | c}) ?? d | e  |  g }", "<f|<a|||b,c>|[d]|e,g>")]
    [InlineData("~{a ?? ''}", "<a||'[]|>")]
    [InlineData("~{f(x-~{b}/y) ?? ~{c}}", "<f|[x-]<b|||>[/y]|<c|||>|>")]
    [InlineData("~{f(~{a ?? b | conn})}", "<f|<a||[b]|conn>||>")]
    [InlineData("~{f(a:b?c, d e )}", "<f|[a:b?c],[d e]||>")]
    [InlineData("~{f(~{a} , b)}", "<f|<a|||>,[b]||>")]
    [InlineData("~{f(~{{x, 'y~{{z')}", "<f|[~{x],'[y~{z]||>")]
    [InlineData("{\"id\": ~{a}}", "[{\"id\": ]<a|||>[}]")]
    [InlineData("x~{{y}", "[x~{y}]")]
    [InlineData("~{{prefix($)}", "[~{prefix($)}]")]
    public void Reads_the_parts(string text, string expected)
    {
        var result = TemplateParser.Parse(text);

        result.Error.Should().BeNull();
        result.Prefix.Should().Be('~');
        Render(result.Template!).Should().Be(expected);
    }

    [Theory]
    [InlineData("~{prefix($)}a~{b}${c}", '$', "[a~{b}]<c|||>")]
    [InlineData("~{prefix($)}${{x", '$', "[${x]")]
    [InlineData("~{prefix($)}${f('~{')}", '$', "<f|'[~{]||>")]
    [InlineData("~{prefix( % )}%{a ?? %{b}}", '%', "<a||<b|||>|>")]
    [InlineData("~{prefix(~)}~{a}", '~', "<a|||>")]
    [InlineData("~{prefix($)}", '$', "[]")]
    public void The_directive_changes_the_prefix(string text, char prefix, string expected)
    {
        var result = TemplateParser.Parse(text);

        result.Error.Should().BeNull();
        result.Prefix.Should().Be(prefix);
        Render(result.Template!).Should().Be(expected);
    }

    [Fact]
    public void An_escape_is_not_an_expression() =>
        TemplateParser.Parse("x~{{y}").Template!.HasExpressions.Should().BeFalse();

    [Fact]
    public void A_template_knows_it_has_expressions() =>
        TemplateParser.Parse("x~{y}").Template!.HasExpressions.Should().BeTrue();

    [Fact]
    public void A_quoted_argument_keeps_commas_and_doubled_quotes()
    {
        var expression = Single("~{f( x , 'a,b''c' )}");

        expression.Arguments.Should().HaveCount(2);
        expression.Arguments.Select(a => a.IsQuoted).Should().Equal(false, true);
        expression.Arguments.Select(a => Render(a.Value)).Should().Equal("[x]", "[a,b'c]");
    }

    [Fact]
    public void An_expression_knows_its_position()
    {
        var parts = TemplateParser.Parse("ab~{c(~{d})}").Template!.Parts;

        var outer = parts[1].Should().BeOfType<ExpressionPart>().Subject;
        outer.Position.Should().Be(2);
        outer.Arguments[0].Value.Parts[0].Should().BeOfType<ExpressionPart>().Which.Position.Should().Be(6);
    }

    [Theory]
    [InlineData("~{f(a, 'q', ~{b}) ?? s | conn}", "~{f(a, ***, ~{b}) ?? *** | conn}")]
    [InlineData("~{f(~{b|c|d}) ?? s|lower|conn}", "~{f(~{b | c | d}) ?? *** | lower | conn}")]
    [InlineData("~{a|b|b|b|b|b|b|b|c}", "~{a | b | b | b | b | b | b | b | c}")]
    [InlineData("~{1pass(op://a/b) ?? x}", "~{1pass(op://a/b) ?? ***}")]
    [InlineData("~{ g:f ( x-~{b('q')}/y , ~{{z ) ?? ~{c} }", "~{g:f(x-~{b(***)}/y, ~{{z) ?? ***}")]
    [InlineData("~{a ?? ''}", "~{a ?? ***}")]
    [InlineData("~{f()}", "~{f}")]
    [InlineData("~{prefix($)}${f(${{x, ${b})}", "${f(${{x, ${b})}")]
    public void Masked_text_hides_quoted_arguments_and_fallbacks(string text, string expected)
    {
        var result = TemplateParser.Parse(text);

        var expression = result.Template!.Parts.Should().ContainSingle().Which.Should().BeOfType<ExpressionPart>().Subject;

        expression.ToMaskedText(result.Prefix).Should().Be(expected);
    }

    [Theory]
    [InlineData("~{secret", 0)]
    [InlineData("~{}secret", 2)]
    [InlineData("~{secret(}", 9)]
    [InlineData("~{secret(a,)}", 11)]
    [InlineData("~{secret(,a)}", 9)]
    [InlineData("~{secret ??}", 11)]
    [InlineData("~{secret ?? a ?? b}", 14)]
    [InlineData("~{secret | }", 11)]
    [InlineData("~{secret | a b}", 13)]
    [InlineData("~{secret | a ?? b}", 13)]
    [InlineData("~{secret | a | }", 15)]
    [InlineData("~{secret | a || b}", 14)]
    [InlineData("~{secret | a | b c}", 17)]
    [InlineData("~{secret | a | b", 0)]
    [InlineData("~{secret|a|a|a|a|a|a|a|a|secret}", 25)]
    [InlineData("~{secret('x)}", 0)]
    [InlineData("~{secret('~{b}')}", 10)]
    [InlineData("~{secret('a'b)}", 12)]
    [InlineData("~{secret(a b(c))}", 12)]
    [InlineData("~{secret(a|b)}", 10)]
    [InlineData("~{secret(a??b)}", 10)]
    [InlineData("~{secret(a{b)}", 10)]
    [InlineData("~{secret:}", 9)]
    [InlineData("~{:secret}", 2)]
    [InlineData("~{a:secret:c}", 10)]
    [InlineData("secret ~{a ?? ~{b", 14)]
    [InlineData("secret ~{a ?? ~{b}", 7)]
    [InlineData("x~{prefix($)}secret", 3)]
    [InlineData("~{prefix(a)}secret", 9)]
    [InlineData("~{prefix}secret", 8)]
    [InlineData("~{prefix($)secret", 11)]
    [InlineData("~{prefix(secret", 9)]
    [InlineData("~{prefix($)}${secret", 12)]
    [InlineData("~{prefix($)}${prefix(#)}secret", 14)]
    public void A_wrong_expression_gives_an_error_at_its_position(string text, int position)
    {
        var result = TemplateParser.Parse(text);

        result.Template.Should().BeNull();
        result.Error!.Position.Should().Be(position);
        result.Error.Reason.Should().NotBeEmpty().And.NotContain("secret");
    }

    [Theory]
    [InlineData("~{Secret}", 2)]
    [InlineData("~{my_secret}", 2)]
    [InlineData("~{-secret}", 2)]
    [InlineData("~{Prefix($)}", 2)]
    [InlineData("~{Co:secret}", 2)]
    [InlineData("~{co:Secret}", 5)]
    [InlineData("~{secret | Slug}", 11)]
    [InlineData("~{secret | trim | a--b}", 18)]
    [InlineData("~{secret | a-}", 11)]
    public void A_name_that_no_function_or_format_can_have_is_an_error_with_the_rule(string text, int position)
    {
        var error = TemplateParser.Parse(text).Error;

        error.Should().Be(new SyntaxError(position, Names.Rule));
    }

    [Fact]
    public void An_unclosed_directive_is_reported_at_its_start() =>
        TemplateParser.Parse("~{prefix($").Error!.Position.Should().Be(0);

    [Fact]
    public void Seventeen_expressions_side_by_side_are_read()
    {
        var result = TemplateParser.Parse(string.Concat(Enumerable.Repeat("~{a}", 17)));

        result.Error.Should().BeNull();
        result.Template!.Parts.Should().HaveCount(17);
    }

    [Fact]
    public void Sixteen_nested_expressions_are_read() => TemplateParser.Parse(Nested(16)).Error.Should().BeNull();

    [Fact]
    public void Seventeen_nested_expressions_are_an_error()
    {
        var result = TemplateParser.Parse(Nested(17));

        result.Template.Should().BeNull();
        result.Error!.Position.Should().Be(16 * "~{secret ?? ".Length);
        result.Error.Reason.Should().NotContain("secret");
    }

    [Theory]
    [InlineData("")]
    [InlineData("~{prefix(")]
    [InlineData("~{prefix($)}")]
    public async Task Random_text_never_throws_or_hangs(string start)
    {
        const string alphabet = "~{}()',?|: $ab";
        var cancellation = TestContext.Current.CancellationToken;
        var parsing = "";

        var run = Task.Run(
            () =>
            {
                var random = new Random(12345);
                for (var i = 0; i < 100_000; i++)
                {
                    var text = start + new string(random.GetItems<char>(alphabet, random.Next(40)));

                    Volatile.Write(ref parsing, text);
                    var result = TemplateParser.Parse(text);

                    if ((result.Template is null) == (result.Error is null) || result.Error?.Position > text.Length)
                        Assert.Fail($"Wrong result for: {text}");
                }
            },
            cancellation);

        try
        {
            await run.WaitAsync(TimeSpan.FromSeconds(10), cancellation);
        }
        catch (TimeoutException)
        {
            Assert.Fail($"The parser hangs on: {Volatile.Read(ref parsing)}");
        }
    }

    private static string Nested(int depth) =>
        string.Concat(Enumerable.Repeat("~{secret ?? ", depth)) + "x" + new string('}', depth);

    private static ExpressionPart Single(string text) =>
        TemplateParser.Parse(text).Template!.Parts.Should().ContainSingle().Which.Should().BeOfType<ExpressionPart>().Subject;

    private static string Render(Template template) => string.Concat(template.Parts.Select(part => part switch
    {
        LiteralPart literal => $"[{literal.Text}]",
        ExpressionPart e =>
            $"<{e.Name}|{string.Join(",", e.Arguments.Select(Render))}|{(e.Fallback is null ? "" : Render(e.Fallback))}"
            + $"|{string.Join(",", e.Formats.Select(format => format.Name))}>",
    }));

    private static string Render(Argument argument) => (argument.IsQuoted ? "'" : "") + Render(argument.Value);
}
