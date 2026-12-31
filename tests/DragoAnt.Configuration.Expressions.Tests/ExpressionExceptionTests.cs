using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class ExpressionExceptionTests
{
    [Fact]
    public void One_mistake_has_its_code_its_key_its_source_and_its_message()
    {
        var error = Fail(Build(("A:B", "~{none}")));

        error.Code.Should().Be("no-value");
        error.Keys.Should().Equal("A:B");
        var mistake = error.Mistakes.Should().ContainSingle().Which;
        (mistake.Code, mistake.Key, mistake.Source, mistake.Message).Should()
            .Be(("no-value", "A:B", "MemoryConfigurationProvider", error.Message));
    }

    [Fact]
    public void Several_mistakes_are_a_list_in_the_order_of_the_lines()
    {
        var error = Fail(Build(("A", "~{none}"), ("B", "~{x"), ("C", "~{config(A)}")));

        error.Code.Should().Be("no-value", "it is the first one");
        error.Mistakes.Select(mistake => (mistake.Code, mistake.Key)).Should().Equal(("no-value", "A"), ("syntax", "B"));
        error.Mistakes.Select(mistake => mistake.Message).Should().Equal(error.Message.Split(Environment.NewLine));
    }

    [Fact]
    public void The_data_has_the_code_and_nothing_else()
    {
        var error = Fail(Build(("A", "~{none}"), ("B", "~{x")));

        error.Data.Keys.Should().BeEquivalentTo(new[] { "Code" });
        error.Data["Code"].Should().Be("no-value").And.Be(error.Code);
    }

    [Fact]
    public void A_mistake_in_the_code_has_no_key()
    {
        var add = () => new ExpressionOptions().AddFunc("config", _ => "");

        var error = add.Should().Throw<ExpressionException>().Which;

        error.Code.Should().Be("reserved-name");
        error.Keys.Should().BeEmpty();
        var mistake = error.Mistakes.Should().ContainSingle().Which;
        mistake.Key.Should().BeNull();
        mistake.Source.Should().BeNull();
    }

    [Fact]
    public void An_error_that_a_function_passes_on_keeps_its_code_and_gets_the_key()
    {
        var error = Fail(Build(("Db", "~{inner}")));

        error.Mistakes.Should().ContainSingle().Which.Should().Match<ExpressionMistake>(mistake =>
            mistake.Code == "expressions-missing" && mistake.Key == "Db" && mistake.Message.StartsWith("Db: "));
    }

    [Fact]
    public void A_text_with_a_line_break_stays_one_line()
    {
        var error = Fail(Build(("A", "~{broken}"), ("B", "~{echo(x\r\ny)}")));

        error.Message.Split('\n').Should().HaveCount(2);
        error.Mistakes[0].Message.Should().Contain("first second").And.Contain("do this and that");
    }

    private static ExpressionException Fail(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        return verify.Should().Throw<ExpressionException>().Which;
    }

    private static IConfigurationRoot Build(params (string Key, string Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
        .AddExpressions(ExpressionMode.Expand, o => o
            .AddFunc("none", _ => null)
            .AddFunc("echo", (_, _) => null)
            .AddFunc("broken", ctx => throw ctx.Fail("first\nsecond.", "do this\r\nand that."))
            .AddFunc("inner", _ =>
            {
                new ConfigurationBuilder().Build().VerifyExpressions();
                return "";
            }))
        .Build();
}
