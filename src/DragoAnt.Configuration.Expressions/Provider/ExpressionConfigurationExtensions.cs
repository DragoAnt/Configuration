using DragoAnt.Configuration.Expressions;
using DragoAnt.Configuration.Expressions.Provider;

namespace Microsoft.Extensions.Configuration;

/// <summary>Adds expressions to a configuration.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/builder/"/></remarks>
/// <example><code>builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", ctx => "abc-50"));</code></example>
public static class ExpressionConfigurationExtensions
{
    /// <summary>Replaces expressions in the values of all sources added before; call it last.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/builder/"/></remarks>
    /// <example><code>builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", ctx => "abc-50"));</code></example>
    public static IConfigurationBuilder AddExpressions(
        this IConfigurationBuilder builder,
        ExpressionMode mode,
        Action<ExpressionOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var sources = builder.Sources;
        var added = sources.OfType<ExpressionConfigurationSource>().FirstOrDefault();
        var source = added ?? new ExpressionConfigurationSource();
        source.Options.Apply(configure);
        source.Settings = new(mode, null);

        if (builder is not IConfigurationRoot)
            RememberingSource.Wrap(sources);

        if (added is null)
        {
            sources.Add(source);
        }
        else if (sources[^1] != source)
        {
            // Added before the old one is removed: a listener of ConfigurationManager must not see raw text in between.
            sources.Add(source);
            sources.Remove(source);
        }

        return builder;
    }
}
