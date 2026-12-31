using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A second call without a mode looks at the host again, and the stricter environment wins.</summary>
[Collection(HostVariables.Name)]
public sealed class SecondCallTests : IDisposable
{
    private readonly HostVariables _variables = new();
    private readonly TempFolder _temp = new();

    public void Dispose()
    {
        _variables.Dispose();
        _temp.Dispose();
    }

    [Theory]
    [InlineData("Development", "Production", "not-local: Production")]
    [InlineData("Development", "Development", CallResult.Replaced)]
    [InlineData("Staging", "Development", "not-local: Staging")]
    public void A_first_call_before_the_host_does_not_hide_its_environment(string variable, string environment, string expected)
    {
        _variables.Set(variable, null);
        var given = new ConfigurationManager();
        given.AddExpressions(_ => { });

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Configuration = given,
            EnvironmentName = environment,
            ContentRootPath = _temp.Path,
        });

        CallResult.Of(builder.Configuration).Should().Be(expected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_source_that_came_after_the_first_call_counts(bool hasManager)
    {
        _variables.Set("Development", null);
        IConfigurationBuilder builder = hasManager ? new ConfigurationManager() : new ConfigurationBuilder();
        builder.AddExpressions(_ => { });

        builder.AddInMemoryCollection([new("environment", "Staging")]);

        CallResult.Of(builder).Should().Be("not-local: Staging");
    }

    [Theory]
    [InlineData("Development", CallResult.Replaced)]
    [InlineData("Production", "not-local: Production")]
    public void Two_calls_on_the_same_host_agree_with_it(string environment, string expected)
    {
        string[] args = [$"--contentRoot={_temp.Path}", $"--environment={environment}"];
        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration.AddExpressions(_ => { });
        var result = "";

        using var host = Host.CreateDefaultBuilder(args)
            .ConfigureAppConfiguration(configuration => configuration.AddExpressions(_ => { }))
            .ConfigureAppConfiguration(configuration => result = CallResult.Of(configuration))
            .Build();

        CallResult.Of(builder.Configuration).Should().Be(expected);
        result.Should().Be(expected);
    }

    [Fact]
    public void After_the_call_on_the_host_the_sources_do_not_count()
    {
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Environment.EnvironmentName = "Development";
        builder.AddConfigurationExpressions(_ => { });

        CallResult.Of(builder.Configuration).Should().Be(CallResult.Replaced);
    }
}
