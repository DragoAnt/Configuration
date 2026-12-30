using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace DragoAnt.Configuration.Expressions.Tests;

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
