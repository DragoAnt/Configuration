using DragoAnt.Configuration.Expressions;
using DragoAnt.Configuration.Expressions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.Extensions.Hosting;

/// <summary>Adds expressions to the configuration of a host.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/host/"/></remarks>
/// <example><code>builder.AddConfigurationExpressions(o => o.AddFunc("stand", ctx => "abc-50"));</code></example>
public static class ExpressionHostExtensions
{
    private static readonly ServiceDescriptor Check = ServiceDescriptor.Singleton<IHostedService, ExpressionStartupCheck>();

    /// <summary>Replaces expressions in a local environment and checks all values at the start of the host; call it after the last source.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/host/"/></remarks>
    /// <example><code>builder.AddConfigurationExpressions(o => o.AddFunc("stand", ctx => "abc-50"));</code></example>
    public static IHostApplicationBuilder AddConfigurationExpressions(
        this IHostApplicationBuilder builder,
        Action<ExpressionOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        AddExpressions(builder.Configuration, builder.Environment, configure);
        AddCheck(builder.Services);
        return builder;
    }

    /// <summary>Replaces expressions in a local environment and checks all values at the start of the host; call it after the last source.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/host/"/></remarks>
    /// <example><code>Host.CreateDefaultBuilder(args).AddConfigurationExpressions(o => o.AddFunc("stand", ctx => "abc-50"));</code></example>
    public static IHostBuilder AddConfigurationExpressions(
        this IHostBuilder builder,
        Action<ExpressionOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        return builder
            .ConfigureAppConfiguration((context, configuration) =>
                AddExpressions(configuration, context.HostingEnvironment, configure))
            .ConfigureServices((_, services) => AddCheck(services));
    }

    private static void AddExpressions(
        IConfigurationBuilder configuration,
        IHostEnvironment environment,
        Action<ExpressionOptions> configure)
    {
        var name = environment.EnvironmentName;
        ExpressionConfigurationExtensions.AddExpressions(
            configuration,
            options =>
            {
                options.ContentRoot ??= environment.ContentRootPath;
                configure(options);
            },
            options => new(options.IsLocal(name) ? ExpressionMode.Expand : ExpressionMode.Verify, name));
    }

    // Hosted services are created and started in the order of their registration.
    private static void AddCheck(IServiceCollection services)
    {
        services.Remove(Check);
        services.Insert(0, Check);
    }
}
