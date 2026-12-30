using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Presets;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Provider;

internal sealed class ExpressionConfigurationProvider : ConfigurationProvider
{
    private readonly ExpressionOptions _options;
    private readonly Func<EvaluationSettings> _settings;
    private readonly Func<IEnumerable<IConfigurationProvider>> _providers;
    private readonly TemplateEvaluator _evaluator;
    private readonly SourceValues _plain;
    private readonly PresetChooser _presets;

    public ExpressionConfigurationProvider(
        ExpressionOptions options,
        ResultCache cache,
        ReplacedFailures replaced,
        ResolutionLog log,
        Func<EvaluationSettings> settings,
        Func<IEnumerable<IConfigurationProvider>> providers)
    {
        _options = options;
        _settings = settings;
        _providers = providers;
        _evaluator = new(options, options.Registry, cache, replaced, log, settings);
        _plain = new(options, this, providers);
        _presets = new(_plain, _evaluator);
        Log = log;
    }

    public ResolutionLog Log { get; }

    public string? PresetKey => _options.PresetKey;

    public IReadOnlyCollection<string> ReferencedKeys => _evaluator.ReferencedKeys;

    public IReadOnlyCollection<ComputedRead> ComputedReads => _evaluator.ComputedReads;

    public string Mode => _settings().Mode.ToString();

    public ChosenPreset? ChoosePreset() => PresetKey is { } presetKey ? _presets.Choose(presetKey) : null;

    public override bool TryGet(string key, out string? value)
    {
        value = null;
        if (PresetKey is { } presetKey)
        {
            if (IsOutsideOfPresets(key))
                return false;
            if (string.Equals(key, presetKey, StringComparison.OrdinalIgnoreCase))
                return TryGetChoice(key, out value);
        }

        var values = ChoosePreset() is { } preset ? _plain.With(preset) : _plain;
        var raw = values.ReadBefore(key);
        if (raw.Preset is null && !NeedsReplacing(raw))
            return false;

        value = raw.Text is null ? null : _evaluator.Evaluate(key, raw, values);
        return true;
    }

    public override IEnumerable<string> GetChildKeys(IEnumerable<string> earlierKeys, string? parentPath)
    {
        if (PresetKey is null || IsOutsideOfPresets(parentPath) || ChoosePreset() is not { } preset)
            return base.GetChildKeys(earlierKeys, parentPath);

        var parentInPreset = PresetSection.KeyOf(preset.Name, parentPath);
        var added = _plain.ProvidersBefore.SelectMany(provider => PresetSection.Children(provider, parentInPreset));
        return base.GetChildKeys(earlierKeys.Concat(added), parentPath);
    }

    public override void Load() => _presets.Forget();

    public override void Set(string key, string? value)
    {
        // The setter of the configuration calls every provider; the real ones keep the value.
        _presets.Forget();
    }

    public override string ToString() => $"DragoAnt.Configuration.Expressions ({Mode})";

    private bool TryGetChoice(string key, out string? value)
    {
        var raw = _plain.ReadBefore(key);
        value = NeedsReplacing(raw) ? _presets.ReadChoice(key, raw) : null;
        return value is not null;
    }

    // Of two providers in one chain the last one has seen all presets, and it was asked first.
    private bool IsOutsideOfPresets(string? key) =>
        (key is not null && PresetSection.Contains(key))
        || _providers().SkipWhile(provider => provider != this).Skip(1).Any(provider => provider is ExpressionConfigurationProvider);

    private static bool NeedsReplacing(RawValue raw) => raw.Text is { } text && TemplateParser.NeedsParsing(text);
}
