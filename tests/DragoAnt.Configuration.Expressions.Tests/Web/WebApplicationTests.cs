using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class WebApplicationTests : ApplicationBuilderTests
{
    [Fact]
    public void A_second_call_keeps_values_that_were_set_in_code()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = Arguments, EnvironmentName = "Development" });
        // A rebuild brings the values of the sources back; a key that no source has would survive it.
        builder.Configuration.AddInMemoryCollection([new("Feature", "off"), new("Urls", "http://localhost:5001")]);
        builder.AddConfigurationExpressions(o => o.AddFunc("stand", _ => "abc-50"));
        builder.Configuration["Feature"] = "on-~{stand}";
        builder.WebHost.UseUrls("http://localhost:5005");
        builder.Configuration.AddInMemoryCollection([new("Late", "~{stand}")]);

        builder.AddConfigurationExpressions(_ => { });

        builder.Configuration["Feature"].Should().Be("on-abc-50");
        builder.Configuration["Late"].Should().Be("abc-50");
        builder.WebHost.GetSetting(WebHostDefaults.ServerUrlsKey).Should().Be("http://localhost:5005");
    }

    [Fact]
    public async Task A_web_application_is_built_in_one_chain()
    {
        await using WebApplication application = WebApplication.CreateBuilder(Arguments).AddConfigurationExpressions(_ => { }).Build();
        var builder = WebApplication.CreateBuilder(Arguments);

        WebApplicationBuilder called = ExpressionHostExtensions.AddConfigurationExpressions(builder, _ => { });
        IHostBuilder older = builder.Host.AddConfigurationExpressions(_ => { });

        application.Should().NotBeNull();
        called.Should().BeSameAs(builder);
        older.Should().BeSameAs(builder.Host);
    }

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
