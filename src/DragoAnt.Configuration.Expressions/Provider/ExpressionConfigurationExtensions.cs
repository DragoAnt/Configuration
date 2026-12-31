using DragoAnt.Configuration.Expressions;
using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Hosting;
using DragoAnt.Configuration.Expressions.Provider;

namespace Microsoft.Extensions.Configuration;

/// <summary>Adds expressions to a configuration, and checks its values.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/builder/#call-it-once-and-last"/></remarks>
/// <example><code>builder.Configuration.AddExpressions(o => o.AddFunc("stand", ctx => "abc-50")); // must be last</code></example>
public static class ExpressionConfigurationExtensions
{
    /// <summary>Replaces expressions in the mode that the program chooses, whatever the environment is; call it after the last source.</summary>
    /// <remarks>
    /// A second call adds to the first: its functions and settings count for all values, its mode replaces the first one, and the sources
    /// in between are replaced too. A setting that it does not name keeps its value. When the call throws, nothing of it is added.
    /// Values are not checked before <see cref="VerifyExpressions"/> or a read:
    /// <see href="https://dragoant.github.io/Configuration/builder/#call-it-once-and-last"/>
    /// </remarks>
    /// <example><code>builder.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", ctx => "abc-50")); // must be last</code></example>
    public static IConfigurationBuilder AddExpressions(
        this IConfigurationBuilder builder,
        ExpressionMode mode,
        Action<ExpressionOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return AddExpressions(builder, configure, (_, _) => new(mode, null));
    }

    /// <summary>Replaces expressions in a local environment, and finds the environment by itself; call it after the last source.</summary>
    /// <remarks>
    /// In an application this is the main call, on <c>builder.Configuration</c>. In an environment that is not local, an expression is an
    /// error when its key is read; call <see cref="VerifyExpressions"/> after <c>Build()</c> to find all mistakes at once.
    /// The environment and the content root come from the host. Without a host the key <c>environment</c> in memory, on the command line or in
    /// variables with a prefix counts together with <c>DOTNET_ENVIRONMENT</c> and <c>ASPNETCORE_ENVIRONMENT</c>: each that is set must be
    /// local, and without any of them it is <c>Production</c>. When the host can have another environment than the found one, the call throws:
    /// set <see cref="ExpressionOptions.EnvironmentName"/> then.
    /// The log of the host is not known here: set <see cref="ExpressionOptions.LoggerFactory"/>, or the entries, also the warnings, stay in
    /// memory until a later call sets it or adds the host. After an earlier call it adds to it and keeps its settings and a mode that the
    /// program has passed. It looks for the environment again, and all that were found must be local. The sources in between are replaced
    /// too. When the call throws, nothing of it is added:
    /// <see href="https://dragoant.github.io/Configuration/builder/#call-it-once-and-last"/>
    /// </remarks>
    /// <example>
    /// <code>builder.Configuration.AddExpressions(o => o.AddExtension&lt;GitExtension&gt;()); // must be last: values added below are not replaced</code>
    /// </example>
    public static IConfigurationBuilder AddExpressions(this IConfigurationBuilder builder, Action<ExpressionOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        return AddExpressions(builder, configure, Directory.GetCurrentDirectory);
    }

    /// <summary>Reads all values once and throws one <see cref="ExpressionException"/> that has every wrong key.</summary>
    /// <remarks>
    /// Call it right after <c>Build()</c>, in a web application on <c>app.Configuration</c>; it also checks the sources that were added after the expressions. It runs the functions of all values.
    /// With <c>AddConfigurationExpressions</c> the host does the same at its start. A section, or a configuration without expressions, is an
    /// error: <see href="https://dragoant.github.io/Configuration/builder/#verify"/>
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
        Func<string> readCurrentFolder)
    {
        var earlier = FindSource(builder)?.Settings;
        if (earlier is { Environments: null })
            return AddExpressions(builder, configure, (_, _) => earlier);
        if (earlier is { Environments: { OfHost.Count: > 0 } known })
            return AddExpressions(builder, configure, (options, _) => options.SettingsOf(known));

        var host = FoundHost.In(builder, readCurrentFolder);
        var names = host.EnvironmentNames;
        if (earlier is not null)
            names = names with { Found = [.. names.Found.Union(earlier.Environments!.Found, StringComparer.OrdinalIgnoreCase)] };

        return AddExpressions(
            builder,
            options =>
            {
                if (earlier is null)
                    options.UseFoundContentRoot(host.ContentRoot);
                configure(options);
            },
            (options, _) => options.SettingsOf(names));
    }

    internal static IConfigurationBuilder AddExpressions(
        IConfigurationBuilder builder,
        Action<ExpressionOptions> configure,
        Func<ExpressionOptions, EvaluationSettings?, EvaluationSettings> settings)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var sources = builder.Sources;
        var earlier = FindSource(builder);
        var source = earlier ?? new ExpressionConfigurationSource();
        var chosen = source.Settings;
        source.Options.Apply(options =>
        {
            configure(options);
            chosen = settings(options, earlier?.Settings);
        });
        source.Settings = chosen;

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

    private static ExpressionConfigurationSource? FindSource(IConfigurationBuilder builder) =>
        builder.Sources.OfType<ExpressionConfigurationSource>().FirstOrDefault();
}
