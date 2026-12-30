using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Parsing;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Provider;

internal sealed class ExpressionConfigurationProvider : ConfigurationProvider, IRawValues
{
    private readonly Func<EvaluationSettings> _settings;
    private readonly Func<IEnumerable<IConfigurationProvider>> _providers;
    private readonly TemplateEvaluator _evaluator;

    public ExpressionConfigurationProvider(
        ExpressionOptions options,
        ResultCache cache,
        ReplacedFailures replaced,
        ResolutionLog log,
        Func<EvaluationSettings> settings,
        Func<IEnumerable<IConfigurationProvider>> providers)
    {
        _settings = settings;
        _providers = providers;
        _evaluator = new(options, options.Registry, cache, replaced, log, this, settings);
        Log = log;
    }

    public ResolutionLog Log { get; }

    public IReadOnlyCollection<string> ReferencedKeys => _evaluator.ReferencedKeys;

    public IReadOnlyCollection<ComputedRead> ComputedReads => _evaluator.ComputedReads;

    public string Mode => _settings().Mode.ToString();

    public override bool TryGet(string key, out string? value)
    {
        var raw = ReadBefore(key);
        if (raw.Text is null || !TemplateParser.NeedsParsing(raw.Text))
        {
            value = null;
            return false;
        }

        value = _evaluator.Evaluate(key, raw);
        return true;
    }

    public override void Set(string key, string? value)
    {
        // The setter of the configuration calls every provider; the real ones keep the value.
    }

    public RawValue ReadBefore(string key) => ReadLast(_providers().TakeWhile(provider => provider != this), key);

    public RawValue ReadFinal(string key) => ReadLast(_providers(), key);

    public override string ToString() => $"DragoAnt.Configuration.Expressions ({Mode})";

    // After a second call of AddExpressions the chain can have two of our providers: a result must not be read as raw text.
    private static RawValue ReadLast(IEnumerable<IConfigurationProvider> providers, string key)
    {
        foreach (var provider in providers.Where(provider => provider is not ExpressionConfigurationProvider).Reverse())
        {
            if (provider.TryGet(key, out var text))
                return new(text, provider);
        }

        return default;
    }
}
