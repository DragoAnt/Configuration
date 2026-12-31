using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The environment of a web application and of a test factory, also with other variables and with changed sources.</summary>
[Collection(HostVariables.Name)]
public sealed class ChangedWebHostTests : IDisposable
{
    private readonly HostVariables _variables = new();
    private readonly WebApplicationFactory<Program> _factory = new();

    public void Dispose()
    {
        _factory.Dispose();
        _variables.Dispose();
    }

    [Fact]
    public void A_file_at_the_start_does_not_choose_the_environment()
    {
        using var temp = new TempFolder();
        var source = new JsonConfigurationSource { Path = Path.Combine(temp.Path, "contoso.json") };
        File.WriteAllText(source.Path, """{"environment":"Development"}""");
        source.ResolveFileProvider();
        var builder = WebApplication.CreateBuilder([]);
        builder.Configuration.Sources.Insert(0, source);

        CallResult.Of(builder.Configuration).Should().Be("not-local: Production");
    }

    [Fact]
    public void An_empty_web_application_is_not_certain()
    {
        _variables.Set(null, "Development");

        CallResult.Of(WebApplication.CreateEmptyBuilder(new()).Configuration).Should().Be(CallResult.NotCertain);
    }

    [Theory]
    [InlineData(null, null, "Production")]
    [InlineData("Development", null, "Development")]
    [InlineData("Staging", null, "Staging")]
    [InlineData("Development", "Production", "Production")]
    [InlineData("Production", "Development", "Development")]
    public void The_older_web_host_without_defaults_is_trusted(string? variable, string? setting, string expected)
    {
        _variables.Set("Staging", variable);
        var (result, environment) = ("", "");
#pragma warning disable ASPDEPR004, ASPDEPR008 // Applications still have it.
        var builder = new WebHostBuilder().Configure(_ => { }).ConfigureAppConfiguration((context, configuration) =>
        {
            environment = context.HostingEnvironment.EnvironmentName;
            result = CallResult.Of(configuration);
        });
        if (setting is not null)
            builder.UseEnvironment(setting);

        using var host = builder.Build();
#pragma warning restore ASPDEPR004, ASPDEPR008

        environment.Should().Be(expected);
        result.Should().Be(expected == "Development" ? CallResult.Replaced : $"not-local: {expected}");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Development", null)]
    [InlineData("Production", null)]
    [InlineData(null, "Development")]
    [InlineData("Production", "Development")]
    [InlineData("Development", "Staging")]
    [InlineData(null, "Staging")]
    public async Task A_factory_needs_no_option_and_the_call_agrees_with_its_host(string? variable, string? environment)
    {
        _variables.Set(variable, variable);
        await using var plain = WithCall("configuration", environment, "plain");
        await using var factory = WithCall("configuration", environment);
        using var plainClient = plain.CreateClient();
        var name = await plainClient.GetStringAsync("/environment", TestContext.Current.CancellationToken);

        if (name != "Development")
        {
            Fail(factory).Message.Should().Contain($"in the environment '{name}'");
            return;
        }

        using var client = factory.CreateClient();
        (await client.GetStringAsync("/db", TestContext.Current.CancellationToken)).Should().Be("hunter2 x 1");
    }

    [Theory]
    [InlineData("Staging", "Development", "#environment-not-certain")]
    [InlineData("Staging", "Production", "in the environment 'Production'")]
    [InlineData(null, null, "in the environment 'Production'")]
    public async Task A_factory_whose_application_has_removed_the_sources_stops_the_start(
        string? environment, string? variable, string expected)
    {
        _variables.Set(null, variable);
        await using var factory = WithCall("cleared", environment);

        Fail(factory).Message.Should().Contain(expected).And.Contain("o.EnvironmentName = builder.Environment.EnvironmentName;");
    }

    private static ExpressionException Fail(WebApplicationFactory<Program> factory) =>
        factory.Invoking(it => it.CreateClient()).Should().Throw<ExpressionException>().Which;

    private WebApplicationFactory<Program> WithCall(string call, string? environment, string? value = null) =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Call", call);
            if (value is not null)
                builder.UseSetting("ConnectionStrings:Main", value);
            if (environment is not null)
                builder.UseEnvironment(environment);
        });
}
