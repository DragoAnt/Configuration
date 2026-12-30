using DragoAnt.Configuration.Expressions;
using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Hosting;
using DragoAnt.Configuration.Expressions.Provider;

namespace Microsoft.Extensions.Configuration;

/// <summary>Adds expressions to a configuration without a host, and checks its values.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/builder/#call-it-once-and-last"/></remarks>
/// <example><code>builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", ctx => "abc-50"));</code></example>
public static class ExpressionConfigurationExtensions
{
    /// <summary>Replaces expressions in the values of all sources that were added before; call it after the last source.</summary>
    /// <remarks>
    /// A second call adds to the first: its functions and settings count for all values, its mode replaces the first one, and the sources
    /// in between are replaced too. A setting that it does not name keeps its value. When the call throws, nothing of it is added.
    /// Values are not checked before <see cref="VerifyExpressions"/> or a read:
    /// <see href="https://dragoant.github.io/Configuration/builder/#call-it-once-and-last"/>
    /// </remarks>
    /// <example><code>builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", ctx => "abc-50"));</code></example>
    public static IConfigurationBuilder AddExpressions(
        this IConfigurationBuilder builder,
        ExpressionMode mode,
        Action<ExpressionOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return AddExpressions(builder, configure, _ => new(mode, null));
    }

    /// <summary>Adds to an earlier call and keeps its mode, its environment and its settings; the sources in between are replaced too.</summary>
    /// <remarks>
    /// Call it after a source that comes later, such as a source of a test. Without an earlier call it is an error. When the call throws,
    /// nothing of it is added: <see href="https://dragoant.github.io/Configuration/builder/#call-it-once-and-last"/>
    /// </remarks>
    /// <example><code>builder.AddExpressions(_ => { });</code></example>
    public static IConfigurationBuilder AddExpressions(this IConfigurationBuilder builder, Action<ExpressionOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);

        var first = builder.Sources.OfType<ExpressionConfigurationSource>().FirstOrDefault() ?? throw Errors.FirstCallMissing();
        return AddExpressions(
            builder,
            configure,
            options => first.Settings.EnvironmentName is { } environment ? options.SettingsOf(environment) : first.Settings);
    }

    /// <summary>Reads all values once and throws one <see cref="ExpressionException"/> that has every wrong key.</summary>
    /// <remarks>
    /// It runs the functions of all values. A host does the same at its start. A section, or a configuration without expressions, is an error:
    /// <see href="https://dragoant.github.io/Configuration/builder/#verify"/>
    /// </remarks>
    /// <example><code>configuration.VerifyExpressions();</code></example>
    public static void VerifyExpressions(this IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ExpressionVerifier.Verify(configuration);
    }

    /// <summary>Reads the values of one section, or all values, and returns every mistake instead of an exception.</summary>
    /// <remarks>
    /// The section is a key and everything below it; the functions of other sections do not run, unless a value of this section reads them.
    /// Without a section it is the same check as <see cref="VerifyExpressions"/>, and only that one looks for unused variables:
    /// <see href="https://dragoant.github.io/Configuration/builder/#find-the-mistakes"/>
    /// </remarks>
    /// <example><code>foreach (var mistake in root.FindExpressionMistakes("Contoso")) Console.Error.WriteLine(mistake.Message);</code></example>
    public static IReadOnlyList<ExpressionMistake> FindExpressionMistakes(this IConfigurationRoot configuration, string? section = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (section is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(section);
        return ExpressionVerifier.Find(configuration, section);
    }

    internal static IConfigurationBuilder AddExpressions(
        IConfigurationBuilder builder,
        Action<ExpressionOptions> configure,
        Func<ExpressionOptions, EvaluationSettings> settings)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var sources = builder.Sources;
        var source = sources.OfType<ExpressionConfigurationSource>().FirstOrDefault() ?? new ExpressionConfigurationSource();
        source.Options.Apply(configure);
        source.Settings = settings(source.Options);

        // ConfigurationManager loads every source again after a Remove, and values that were set in code are lost; so there the old entry stays.
        if (builder is not IConfigurationRoot)
        {
            RememberingSource.Wrap(sources);
            sources.Remove(source);
        }

        if (sources.LastOrDefault() != source)
            sources.Add(source);
        return builder;
    }
}
