using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class FoundWebApplicationTests : FoundHostTests
{
    protected override IHost Build(string[] args, string? environment, string? contentRoot, Action<IConfigurationBuilder> configure)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            EnvironmentName = environment,
            ContentRootPath = contentRoot,
        });
        configure(builder.Configuration);
        return builder.Build();
    }
}

public sealed class FoundSlimWebApplicationTests : FoundHostTests
{
    protected override IHost Build(string[] args, string? environment, string? contentRoot, Action<IConfigurationBuilder> configure)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            Args = args,
            EnvironmentName = environment,
            ContentRootPath = contentRoot,
        });
        configure(builder.Configuration);
        return builder.Build();
    }
}

public sealed class FoundDefaultWebHostTests : FoundHostTests
{
    protected override IHost Build(string[] args, string? environment, string? contentRoot, Action<IConfigurationBuilder> configure)
    {
        var builder = Host.CreateDefaultBuilder(args).ConfigureWebHostDefaults(web => web.Configure(_ => { }));
        if (environment is not null)
            builder.UseEnvironment(environment);
        if (contentRoot is not null)
            builder.UseContentRoot(contentRoot);
        return builder.ConfigureAppConfiguration(configure).Build();
    }
}
