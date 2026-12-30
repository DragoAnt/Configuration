using System.Runtime.CompilerServices;
using DragoAnt.Configuration.Expressions.Evaluation;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Provider;

internal sealed class ExpressionConfigurationSource : IConfigurationSource
{
    // ConfigurationManager builds all providers again when a source is removed or inserted; the results must stay.
    private readonly ConditionalWeakTable<IConfigurationRoot, ResultCache> _caches = [];

    public ExpressionOptions Options { get; } = new();

    public EvaluationSettings Settings { get; set; } = new(ExpressionMode.Verify, null);

    public IConfigurationProvider Build(IConfigurationBuilder builder)
    {
        if (builder is IConfigurationRoot root)
            return new ExpressionConfigurationProvider(Options, _caches.GetValue(root, _ => new()), () => Settings, () => root.Providers);

        var settings = Settings;
        var earlier = EarlierProviders(builder);
        return new ExpressionConfigurationProvider(Options, new ResultCache(), () => settings, () => earlier);
    }

    private List<IConfigurationProvider> EarlierProviders(IConfigurationBuilder builder) =>
    [
        .. builder.Sources
            .TakeWhile(source => source != this)
            .Select(source => source is RememberingSource { Provider: { } provider }
                ? provider
                : throw Errors.SourceAddedLater(source.GetType().Name)),
    ];
}
