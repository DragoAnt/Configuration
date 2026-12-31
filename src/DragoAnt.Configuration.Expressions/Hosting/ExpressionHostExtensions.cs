using DragoAnt.Configuration.Expressions;
using DragoAnt.Configuration.Expressions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.Extensions.Hosting;

/// <summary>Adds expressions to the configuration of a host, with a check at its start and its log.</summary>
/// <remarks>
/// This is the second way: <c>builder.Configuration.AddExpressions</c> does the same without the check and the log. When the code has both,
/// both count, and the stricter environment wins:
/// <see href="https://dragoant.github.io/Configuration/host/#what-the-call-does"/>
/// </remarks>
/// <example><code>builder.AddConfigurationExpressions(o => o.AddFunc("stand", ctx => "abc-50")); // must be last</code></example>
public static class ExpressionHostExtensions
{
    /// <summary>Replaces expressions in a local environment and checks all values at the start of the host; call it after the last source.</summary>
    /// <remarks>
    /// A value is replaced as soon as the call returns. In an environment that is not local, an expression stops the start.
    /// The builder comes back with its own type, so <c>Build()</c> can follow in the same chain.
    /// A second call adds to the first: its functions and settings count for all values, and the sources in between are replaced too.
    /// A setting that it does not name keeps its value, also a switch such as <see cref="ExpressionOptions.UseTextFormats"/>.
    /// When the call throws, nothing of it is added:
    /// <see href="https://dragoant.github.io/Configuration/host/#call-it-a-second-time"/>
    /// </remarks>
    /// <example><code>builder.AddConfigurationExpressions(o => o.AddFunc("stand", ctx => "abc-50")); // must be last</code></example>
    public static TBuilder AddConfigurationExpressions<TBuilder>(
        this TBuilder builder,
        Action<ExpressionOptions> configure)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        AddExpressions(builder.Configuration, builder.Environment, configure);
        StartupCheckServices.PutFirst(builder.Services);
        return builder;
    }

    /// <summary>Replaces expressions in a local environment and checks all values at the start of the host; call it after the last source.</summary>
    /// <remarks>
    /// The callback runs in <c>Build</c>, in the order of the calls of <c>ConfigureAppConfiguration</c>, so a mistake in it is an error there.
    /// A second call adds to the first: its functions and settings count for all values, and the sources in between are replaced too.
    /// A setting that it does not name keeps its value, also a switch such as <see cref="ExpressionOptions.UseTextFormats"/>:
    /// <see href="https://dragoant.github.io/Configuration/host/#call-it-a-second-time"/>
    /// </remarks>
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
            .ConfigureServices((_, services) => StartupCheckServices.PutFirst(services));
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
                options.UseContentRootOfHost(environment.ContentRootPath);
                configure(options);
            },
            (options, earlier) =>
            {
                if (earlier is { Mode: ExpressionMode.Reject, Environments: null })
                    return earlier;

                var names = earlier?.Environments ?? new();
                return options.SettingsOf(names with { OfHost = [name, .. names.OfHost.Except([name], StringComparer.OrdinalIgnoreCase)] });
            });
    }
}
