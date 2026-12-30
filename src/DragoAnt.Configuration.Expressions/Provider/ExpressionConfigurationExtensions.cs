using DragoAnt.Configuration.Expressions;
using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Hosting;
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
        ArgumentNullException.ThrowIfNull(configure);
        return AddExpressions(builder, configure, _ => new(mode, null));
    }

    /// <summary>Reads all values once and throws one error that has every wrong key.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/builder/#verify"/></remarks>
    /// <example><code>configuration.VerifyExpressions();</code></example>
    public static void VerifyExpressions(this IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ExpressionVerifier.Verify(configuration);
    }

    internal static IConfigurationBuilder AddExpressions(
        IConfigurationBuilder builder,
        Action<ExpressionOptions> configure,
        Func<ExpressionOptions, EvaluationSettings> settings)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var sources = builder.Sources;
        var added = sources.OfType<ExpressionConfigurationSource>().FirstOrDefault();
        var mustMove = added is not null && sources[^1] != added;
        if (mustMove && builder is IConfigurationRoot && sources.OfType<StreamConfigurationSource>().FirstOrDefault() is { } stream)
            throw Errors.StreamSource(stream.GetType().Name);

        var source = added ?? new ExpressionConfigurationSource();
        source.Options.Apply(configure);
        source.Settings = settings(source.Options);

        if (builder is not IConfigurationRoot)
            RememberingSource.Wrap(sources);

        if (added is null)
        {
            sources.Add(source);
        }
        else if (mustMove)
        {
            // Added before the old one is removed: a listener of ConfigurationManager must not see raw text in between.
            sources.Add(source);
            sources.Remove(source);
        }

        return builder;
    }
}
