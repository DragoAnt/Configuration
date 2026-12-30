using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A key that nobody sets is often a wrong name, so it has another code than a store that has nothing.</summary>
public sealed class KeyNotSetTests
{
    private const string Secret = "hunter2";

    private readonly EvaluatorHost _host = new();

    [Theory]
    [InlineData("~{config(Db:Host)}", "Db:Host")]
    [InlineData("~{var(Host)}", "ConfigurationExpressions:Vars:Host")]
    [InlineData("~{config(A) ?? ~{config(B)}}", "B")]
    public void A_key_that_is_not_set_has_its_own_code_and_is_named(string text, string key)
    {
        var error = _host.Fail(text);

        error.Code.Should().Be("key-not-set");
        error.Message.Should().Contain($"the key {key} is not set.").And.Contain($"Fix: add {key} ").And.EndWith("#key-not-set");
    }

    [Theory]
    [InlineData("~{config('hunter2')}")]
    [InlineData("~{var('hunter2')}")]
    [InlineData("~{config(~{secret})}")]
    [InlineData("~{var(~{secret})}")]
    public void A_key_that_can_be_a_secret_has_the_same_code_and_is_not_shown(string text)
    {
        _host.Options.AddFunc("secret", _ => Secret);

        var error = _host.Fail(text);

        error.Code.Should().Be("key-not-set");
        error.Message.Should().Contain("has no value: the key is not set.").And.NotContain(Secret);
    }

    [Fact]
    public void A_function_without_a_value_keeps_its_code()
    {
        _host.Options.AddFunc("none", _ => null).AddFunc("thrown", ctx => throw ctx.NoValue());

        _host.Fail("~{none}").Code.Should().Be("no-value");
        _host.Fail("~{thrown}").Code.Should().Be("no-value");
    }

    [Fact]
    public void A_preset_that_nobody_chooses_is_no_missing_key()
    {
        var root = new ConfigurationBuilder()
            .AddInMemoryCollection([new("A", "~{preset}")])
            .AddExpressions(ExpressionMode.Expand, o => o.UsePresets())
            .Build();

        var read = () => root["A"];

        read.Should().Throw<ExpressionException>().Which.Code.Should().Be("no-value");
    }
}
