using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Variables;

/// <summary>A variable that is not set is often a typo, so the error names the similar one.</summary>
public sealed class NearVariableTests
{
    private const string Vars = "ConfigurationExpressions:Vars";
    private const string Stage = "ConfigurationExpressions:Presets:stage";
    private const string Secret = "hunter2";
    private const string Suggestion = "Did you mean";

    [Fact]
    public void A_similar_variable_that_is_set_is_named_without_its_value()
    {
        var error = Fail(_ => { }, "~{var(Domian)}", ($"{Vars}:Domain", Secret));

        error.Code.Should().Be("key-not-set");
        error.Message.Should().Contain($"the key {Vars}:Domian is not set. Did you mean Domain? Source: ").And.NotContain(Secret);
    }

    [Fact]
    public void A_similar_variable_that_is_only_declared_is_named() =>
        Fail(o => o.AddVar("Db:Host", "the server"), "~{var(Db:Hots)}").Message.Should().Contain("Did you mean Db:Host?");

    [Fact]
    public void A_function_that_reads_a_variable_gets_the_suggestion_too()
    {
        var set = Fail(_ => { }, "~{read(Domian)}", ($"{Vars}:Domain", Secret));
        var declared = Fail(o => o.AddVar("Domain", "the domain").AddFunc("own", ctx => ctx.ReadVariable("Domian")), "~{own}");

        foreach (var error in new[] { set, declared })
        {
            error.Code.Should().Be("no-value");
            error.Message.Should().Contain("has no value. A variable that the function reads is not set. Did you mean Domain?").And
                .NotContain(Secret);
        }
    }

    [Fact]
    public void A_function_whose_variable_is_set_gets_no_suggestion() =>
        Fail(
            o => o.AddFunc("own", ctx => ctx.ReadVariable("Host") is null ? "" : null),
            "~{own}",
            ($"{Vars}:Host", "x"),
            ($"{Vars}:Hosts", "x")).Message.Should().Contain("has no value.").And.NotContain(Suggestion);

    [Theory]
    [InlineData("~{var(Queue)}")]
    [InlineData("~{read(Queue)}")]
    [InlineData("~{config(ConfigurationExpressions:Vars:Domian)}")]
    [InlineData("~{config(Domian)}")]
    [InlineData("~{none}")]
    public void Without_a_similar_variable_and_for_config_there_is_no_suggestion(string text) =>
        Fail(_ => { }, text, ($"{Vars}:Domain", "x")).Message.Should().NotContain(Suggestion);

    [Theory]
    [InlineData("~{var('hunter3')}")]
    [InlineData("~{var(~{secret})}")]
    [InlineData("~{read('hunter3')}")]
    [InlineData("~{read(~{secret})}")]
    public void A_name_that_can_be_a_secret_gets_no_suggestion(string text) =>
        Fail(_ => { }, text, ($"{Vars}:hunter4", "x")).Message.Should().NotContain(Suggestion).And.NotContain("hunter");

    [Fact]
    public void A_declared_name_is_right_so_it_gets_no_suggestion() =>
        Fail(o => o.AddVar("Host", "the server"), "~{var(Host)}", ($"{Vars}:Hosts", "x")).Message.Should()
            .Contain("It is: the server.").And.NotContain(Suggestion);

    [Theory]
    [InlineData("Domain", null)]
    [InlineData("Domains:Main", "x")]
    public void A_name_without_a_text_is_not_suggested(string name, string? value) =>
        Fail(_ => { }, "~{var(Domain)}", ($"{Vars}:{name}", value)).Message.Should().NotContain(Suggestion);

    [Theory]
    [InlineData("stage", true)]
    [InlineData("", false)]
    public void A_variable_of_a_preset_counts_only_when_the_preset_is_chosen(string preset, bool isNamed)
    {
        var error = Fail(
            o => o.UsePresets(),
            "~{var(Domian)}",
            ("ConfigurationExpressions:Preset", preset),
            ($"{Stage}:{Vars}:Domain", "x"));

        error.Message.Contains("Did you mean Domain?").Should().Be(isNamed);
    }

    private static ExpressionException Fail(Action<ExpressionOptions> configure, string text, params (string Key, string? Value)[] values)
    {
        var root = new ConfigurationBuilder()
            .AddInMemoryCollection(values.Append(("Main", text)).Select(value => new KeyValuePair<string, string?>(value.Item1, value.Item2)))
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.AddFunc("read", (ctx, name) => ctx.ReadVariable(name)).AddFunc("none", _ => null).AddFunc("secret", _ => "hunter3");
                configure(o);
            })
            .Build();

        var read = () => root["Main"];
        return read.Should().Throw<ExpressionException>().Which;
    }
}
