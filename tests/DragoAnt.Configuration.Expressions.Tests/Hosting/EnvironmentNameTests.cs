using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The user tells the environment with an option, and the errors name its line.</summary>
[Collection(HostVariables.Name)]
public sealed class EnvironmentNameTests : IDisposable
{
    private const string Line = "o.EnvironmentName = builder.Environment.EnvironmentName;";

    private readonly HostVariables _variables = new();

    public void Dispose() => _variables.Dispose();

    [Theory]
    [InlineData("Development", CallResult.Replaced)]
    [InlineData("development", CallResult.Replaced)]
    [InlineData("Staging", "not-local: Staging")]
    [InlineData("", "not-local: ")]
    public void The_option_wins_over_what_is_found(string told, string expected)
    {
        _variables.Set("Production", "Development");

        CallResult.Of(new ConfigurationBuilder(), o => o.EnvironmentName = told).Should().Be(expected);
        CallResult.Of(Host.CreateApplicationBuilder([]).Configuration, o => o.EnvironmentName = told).Should().Be(expected);
        CallResult.Of(Host.CreateEmptyApplicationBuilder(null).Configuration, o => o.EnvironmentName = told).Should().Be(expected);
    }

    [Theory]
    [InlineData("Development", CallResult.Replaced)]
    [InlineData("Staging", "not-local: Staging")]
    public void The_line_of_the_error_works_when_the_host_or_its_sources_were_changed(string environment, string expected)
    {
        _variables.Set("Development", null);
        var changed = Host.CreateApplicationBuilder(["--environment=Production"]);
        changed.Environment.EnvironmentName = environment;
        var cleared = Host.CreateApplicationBuilder([$"--environment={environment}"]);
        cleared.Configuration.Sources.Clear();

        foreach (var builder in new[] { changed, cleared })
            CallResult.Of(builder.Configuration, o => o.EnvironmentName = builder.Environment.EnvironmentName).Should().Be(expected);

        var root = cleared.Configuration.Sources.OfType<ExpressionConfigurationSource>().Single().Options.ContentRoot!;
        Path.TrimEndingDirectorySeparator(root).Should().Be(Path.TrimEndingDirectorySeparator(cleared.Environment.ContentRootPath));
    }

    [Fact]
    public void The_error_of_a_host_that_is_not_certain_names_the_line_and_the_found_environment()
    {
        _variables.Set("Development", null);
        var builder = Host.CreateEmptyApplicationBuilder(null).Configuration;
        IConfigurationSource[] before = [.. builder.Sources];

        var error = builder.Invoking(it => it.AddExpressions(_ => { })).Should().Throw<ExpressionException>().Which;

        error.Code.Should().Be(CallResult.NotCertain);
        error.Message.Should().Contain("'Development'").And.Contain($"Fix: add the line {Line}");
        builder.Sources.Should().Equal(before);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void The_error_of_a_value_names_the_line_only_when_nobody_told_the_environment(string environment)
    {
        _variables.Set(environment, null);
        var found = Fail(Create().AddExpressions(AddStand));
        var told = Fail(Create().AddExpressions(o =>
        {
            AddStand(o);
            o.EnvironmentName = environment;
        }));
        var host = Host.CreateApplicationBuilder([]);
        host.Configuration.AddInMemoryCollection([new("Db", "~{stand}")]);

        found.Message.Should().Contain(Line);
        told.Message.Should().Contain($"'{environment}'").And.NotContain(Line);
        Fail(host.AddConfigurationExpressions(AddStand).Configuration).Message.Should().Contain($"'{environment}'").And.NotContain(Line);
    }

    [Fact]
    public void No_option_is_needed_when_expressions_are_replaced_everywhere()
    {
        _variables.Set("Development", null);

        CallResult.Of(Host.CreateEmptyApplicationBuilder(null).Configuration, o => o.ExpandEverywhere()).Should().Be(CallResult.Replaced);
    }

    [Theory]
    [InlineData("Production", "Development")]
    [InlineData("Development", "Production")]
    public void With_the_call_on_the_host_both_must_be_local(string environment, string told)
    {
        var builder = Host.CreateApplicationBuilder([$"--environment={environment}"]);
        builder.Configuration.AddInMemoryCollection([new("Db", "~{stand}")]);

        builder.AddConfigurationExpressions(o =>
        {
            AddStand(o);
            o.EnvironmentName = told;
        });

        Fail(builder.Configuration).Message.Should().Contain("'Production'");
    }

    [Fact]
    public void A_later_call_can_tell_the_environment_and_a_call_that_throws_does_not()
    {
        _variables.Set("Development", "Staging");
        var builder = Create();
        builder.AddExpressions(AddStand);
        Fail(builder).Message.Should().Contain("'Staging'");

        builder.Invoking(it => it.AddExpressions(o =>
        {
            o.EnvironmentName = "Development";
            throw new TimeoutException();
        })).Should().Throw<TimeoutException>();
        Fail(builder.AddExpressions(_ => { })).Message.Should().Contain("'Staging'");

        builder.AddExpressions(o => o.EnvironmentName = "Development");
        builder.Build()["Db"].Should().Be("abc-50");
    }

    [Fact]
    public void A_later_call_that_is_not_certain_throws_and_changes_nothing()
    {
        _variables.Set("Test", null);
        var builder = Create().SetBasePath(AppContext.BaseDirectory).AddExpressions(AddStand);

        builder.Invoking(it => it.AddExpressions(o => o.LocalEnvironments.Add("Test"))).Should().Throw<ExpressionException>()
            .Which.Code.Should().Be(CallResult.NotCertain);

        builder.Sources.OfType<ExpressionConfigurationSource>().Single().Options.LocalEnvironments.Should().Equal("Development");
        Fail(builder).Message.Should().Contain("'Test'");
    }

    [Fact]
    public void A_mode_in_the_call_wins_over_the_option()
    {
        var builder = Create().AddExpressions(ExpressionMode.Expand, o =>
        {
            AddStand(o);
            o.EnvironmentName = "Production";
        });

        builder.Build()["Db"].Should().Be("abc-50");
    }

    private static IConfigurationBuilder Create() => new ConfigurationBuilder().AddInMemoryCollection([new("Db", "~{stand}")]);

    private static void AddStand(ExpressionOptions options) => options.AddFunc("stand", _ => "abc-50");

    private static ExpressionException Fail(IConfigurationBuilder builder) =>
        builder.Build().Invoking(it => it["Db"]).Should().Throw<ExpressionException>().Which;
}
