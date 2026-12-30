using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

public abstract class ApplicationBuilderTests : HostTests
{
    private IHostApplicationBuilder _builder = null!;
    private Func<IHost> _build = null!;

    protected void Use(IHostApplicationBuilder builder, Func<IHost> build) => (_builder, _build) = (builder, build);

    protected override void AddServices(Action<IServiceCollection> add) => add(_builder.Services);

    protected override void AddExpressions(Action<ExpressionOptions> configure) =>
        _builder.AddConfigurationExpressions(configure).Should().BeSameAs(_builder);

    protected override void AddLater(string key, string value) =>
        _builder.Configuration.AddInMemoryCollection([new(key, value)]);

    protected override IHost Build() => _build();

    protected override Action AddToNull() => () => ((IHostApplicationBuilder)null!).AddConfigurationExpressions(_ => { });

    protected override async Task CheckOverrideOfReferencedKey() => (await Start())["Db"].Should().Be("r-b");
}

public sealed class WebApplicationTests : ApplicationBuilderTests
{
    protected override void CreateBuilder(string environment, string contentRoot)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = Arguments,
            EnvironmentName = environment,
            ContentRootPath = contentRoot,
        });
        builder.WebHost.UseTestServer();
        Use(builder, builder.Build);
    }
}

public sealed class HostApplicationTests : ApplicationBuilderTests
{
    protected override void CreateBuilder(string environment, string contentRoot)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = Arguments,
            EnvironmentName = environment,
            ContentRootPath = contentRoot,
        });
        Use(builder, builder.Build);
    }
}

public sealed class DefaultBuilderTests : HostTests
{
    private IHostBuilder _builder = null!;

    protected override void CreateBuilder(string environment, string contentRoot) =>
        _builder = Host.CreateDefaultBuilder(Arguments).UseEnvironment(environment).UseContentRoot(contentRoot);

    protected override void AddServices(Action<IServiceCollection> add) => _builder.ConfigureServices(add);

    protected override void AddExpressions(Action<ExpressionOptions> configure) =>
        _builder.AddConfigurationExpressions(configure).Should().BeSameAs(_builder);

    protected override void AddLater(string key, string value) =>
        _builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection([new(key, value)]));

    protected override IHost Build() => _builder.Build();

    protected override Action AddToNull() => () => ((IHostBuilder)null!).AddConfigurationExpressions(_ => { });

    protected override async Task CheckOverrideOfReferencedKey()
    {
        var error = await FailStart();

        error.Keys.Should().Equal("Domain");
        error.Message.Should().StartWith("Domain: ").And.Contain("config()").And.Contain("also has a value for it").And
            .Contain("Source: MemoryConfigurationProvider").And.Contain("Fix: ").And.EndWith("#later-override");
    }
}
