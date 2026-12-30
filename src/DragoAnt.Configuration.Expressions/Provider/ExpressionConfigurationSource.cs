using System.Runtime.CompilerServices;
using DragoAnt.Configuration.Expressions.Evaluation;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Provider;

internal sealed class ExpressionConfigurationSource : IConfigurationSource
{
    // ConfigurationManager builds all providers again when a source is removed or inserted, and a second call builds one more; the memory must stay.
    private readonly ConditionalWeakTable<IConfigurationRoot, Memory> _memories = new();

    public ExpressionOptions Options { get; } = new();

    public EvaluationSettings Settings { get; set; } = new(ExpressionMode.Verify, null);

    public IConfigurationProvider Build(IConfigurationBuilder builder)
    {
        if (builder is IConfigurationRoot root)
            return Create(_memories.GetValue(root, _ => CreateMemory()), () => Settings, () => root.Providers);

        var settings = Settings;
        var earlier = EarlierProviders(builder);
        return Create(CreateMemory(), () => settings, () => earlier);
    }

    private Memory CreateMemory() => new(new(), new(), new(Options));

    private ExpressionConfigurationProvider Create(
        Memory memory,
        Func<EvaluationSettings> settings,
        Func<IEnumerable<IConfigurationProvider>> providers) =>
        new(Options, memory.Results, memory.Replaced, memory.Log, settings, providers);

    private List<IConfigurationProvider> EarlierProviders(IConfigurationBuilder builder) =>
    [
        .. builder.Sources
            .TakeWhile(source => source != this)
            .Select(source => source is RememberingSource { Provider: { } provider }
                ? provider
                : throw Errors.SourceAddedLater(source.GetType().Name)),
    ];

    private sealed record Memory(ResultCache Results, ReplacedFailures Replaced, ResolutionLog Log);
}
