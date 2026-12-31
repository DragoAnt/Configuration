using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>HostBuilder fills its own configuration first, reads its environment from it, and gives it to the application.</summary>
[Collection(HostVariables.Name)]
public sealed class OlderHostTests : IDisposable
{
    private readonly HostVariables _variables = new();
    private readonly TempFolder _temp = new();

    public void Dispose()
    {
        _variables.Dispose();
        _temp.Dispose();
    }

    [Theory]
    [InlineData("Development", null, null, "Production")]
    [InlineData(null, null, null, "Production")]
    [InlineData("Development", "DOTNET_", null, "Development")]
    [InlineData("Staging", "DOTNET_", null, "Staging")]
    [InlineData("Development", "CONTOSO_", null, "Staging")]
    [InlineData("Development", "DOTNET_", "Production", "Production")]
    [InlineData("Production", "DOTNET_", "Development", "Development")]
    public void A_host_without_defaults_is_trusted(string? variable, string? prefix, string? setting, string expected)
    {
        _variables.Set(variable, null, plain: "Development");
        using var other = new ProcessVariable("CONTOSO_ENVIRONMENT", "Staging");
        var builder = new HostBuilder();
        if (prefix is not null)
            builder.ConfigureHostConfiguration(configuration => configuration.AddEnvironmentVariables(prefix));
        if (setting is not null)
            builder.UseEnvironment(setting);

        var (result, environment) = ResultInApplication(builder);

        environment.Should().Be(expected);
        result.Should().Be(expected == "Development" ? CallResult.Replaced : $"not-local: {expected}");
    }

    [Fact]
    public void Another_configuration_in_its_place_is_not_trusted()
    {
        _variables.Set("Development", null);
        var inner = new ConfigurationBuilder().AddInMemoryCollection([new("environment", "Development")]).Build();

        var (result, environment) = ResultInApplication(new HostBuilder(), configuration =>
        {
            configuration.Sources.Clear();
            configuration.AddConfiguration(inner, shouldDisposeConfiguration: true);
        });

        environment.Should().Be("Production");
        result.Should().Be(CallResult.NotCertain);
    }

    [Theory]
    [InlineData("Development", null, true, CallResult.NotCertain)]
    [InlineData("Development", null, false, CallResult.NotCertain)]
    [InlineData(null, "Development", true, CallResult.NotCertain)]
    [InlineData(null, "Development", false, CallResult.NotCertain)]
    [InlineData("Development", "Staging", true, "not-local: Staging")]
    [InlineData(null, null, false, "not-local: Production")]
    public void While_the_configuration_of_the_host_is_filled_nothing_is_certain(
        string? dotnet, string? aspNetCore, bool hasDefaults, string expected)
    {
        _variables.Set(dotnet, aspNetCore);
        var result = "";
        var builder = (hasDefaults ? Host.CreateDefaultBuilder([]) : new HostBuilder())
            .ConfigureHostConfiguration(configuration => result = CallResult.Of(configuration))
            .UseEnvironment("Production");

        // The error of the call was caught, and the host is not started.
        using var host = builder.Build();

        result.Should().Be(expected);
    }

    [Fact]
    public void A_file_of_the_host_can_name_another_environment()
    {
        _variables.Set("Development", null);
        var file = Path.Combine(_temp.Path, "hostsettings.json");
        File.WriteAllText(file, """{"environment":"Production"}""");
        var result = "";

        using var host = Host.CreateDefaultBuilder([])
            .ConfigureHostConfiguration(configuration => result = CallResult.Of(configuration.AddJsonFile(file)))
            .Build();

        result.Should().Be(CallResult.NotCertain);
    }

    [Theory]
    [InlineData("DOTNET_")]
    [InlineData("ASPNETCORE_")]
    [InlineData("contentRoot")]
    public void A_builder_with_the_variables_or_the_content_root_of_a_host_is_not_certain(string kind)
    {
        _variables.Set("Development", "Development");
        foreach (var builder in new IConfigurationBuilder[] { new ConfigurationManager(), new ConfigurationBuilder() })
        {
            _ = kind == "contentRoot"
                ? builder.AddInMemoryCollection([new(kind, _temp.Path)])
                : builder.AddEnvironmentVariables(kind);

            CallResult.Of(builder).Should().Be(CallResult.NotCertain);
        }
    }

    private static (string Result, string Environment) ResultInApplication(IHostBuilder builder, Action<IConfigurationBuilder>? change = null)
    {
        var (result, environment) = ("", "");
        using var host = builder
            .ConfigureAppConfiguration((context, configuration) =>
            {
                environment = context.HostingEnvironment.EnvironmentName;
                change?.Invoke(configuration);
                result = CallResult.Of(configuration);
            })
            .Build();
        return (result, environment);
    }
}
