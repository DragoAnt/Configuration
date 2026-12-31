using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The call gives the type of its builder back; most of it is checked by the compiler.</summary>
public sealed class HostChainTests
{
    [Fact]
    public void A_host_is_built_in_one_chain()
    {
        using IHost host = Host.CreateApplicationBuilder([]).AddConfigurationExpressions(_ => { }).Build();

        host.Should().NotBeNull();
    }

    [Fact]
    public void An_extension_call_and_a_static_call_give_the_type_of_the_builder()
    {
        var builder = Host.CreateApplicationBuilder([]);

        HostApplicationBuilder extension = builder.AddConfigurationExpressions(_ => { });
        HostApplicationBuilder called = ExpressionHostExtensions.AddConfigurationExpressions(builder, _ => { });

        extension.Should().BeSameAs(builder);
        called.Should().BeSameAs(builder);
    }

    [Fact]
    public void A_variable_of_the_interface_works_in_both_calls_and_as_a_method_group()
    {
        IHostApplicationBuilder builder = Host.CreateApplicationBuilder([]);
        Func<IHostApplicationBuilder, Action<ExpressionOptions>, IHostApplicationBuilder> add = ExpressionHostExtensions.AddConfigurationExpressions;

        IHostApplicationBuilder extension = builder.AddConfigurationExpressions(_ => { });
        IHostApplicationBuilder called = ExpressionHostExtensions.AddConfigurationExpressions(builder, _ => { });

        extension.Should().BeSameAs(builder);
        called.Should().BeSameAs(builder);
        add(builder, _ => { }).Should().BeSameAs(builder);
    }

    [Fact]
    public void The_older_host_builder_keeps_its_own_method()
    {
        var builder = new HostBuilder();

        IHostBuilder extension = builder.AddConfigurationExpressions(_ => { });
        IHostBuilder called = ExpressionHostExtensions.AddConfigurationExpressions(builder, _ => { });
        using IHost host = Host.CreateDefaultBuilder([]).AddConfigurationExpressions(_ => { }).Build();

        extension.Should().BeSameAs(builder);
        called.Should().BeSameAs(builder);
        host.Should().NotBeNull();
    }
}
