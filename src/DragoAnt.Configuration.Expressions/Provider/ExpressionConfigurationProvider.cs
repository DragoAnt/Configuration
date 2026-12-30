using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Presets;
using DragoAnt.Configuration.Expressions.Registration;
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
    private readonly ForeignValues _foreign;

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
        _presets = new(options, _plain, _evaluator);
        _foreign = new(options, providers);
        Log = log;
    }

    public ResolutionLog Log { get; }

    public ExpressionOptions Options => _options;

    public bool ReplacesValues => _settings().Mode == ExpressionMode.Expand;

    public string? PresetKey => _options.PresetKey;

    public PresetSection Presets => _options.Section.Presets;

    public IReadOnlyCollection<string> ReferencedKeys => _evaluator.ReferencedKeys;

    public IReadOnlyCollection<ComputedRead> ComputedReads => _evaluator.ComputedReads;

    public string Mode => _settings().Mode.ToString();

    public ChosenPreset? ChoosePreset() => PresetKey is { } presetKey ? _presets.Choose(presetKey) : null;

    /// <summary>Throws when the options say that no source may follow, and one does.</summary>
    /// <remarks>A provider of <c>ConfigurationBuilder</c> knows only the earlier ones; there the source has checked it.</remarks>
    public void CheckIsLast()
    {
        if (!_options.ChecksOrder)
            return;

        var later = _providers().SkipWhile(provider => provider != this).Skip(1).ToList();
        if (later.Count > 0 && !later.Exists(provider => provider is ExpressionConfigurationProvider))
            throw NotLast([.. later.Select(provider => new RawValue(null, provider).Source)]);
    }

    public ExpressionException NotLast(IReadOnlyList<string> later)
    {
        Log.AddLaterSources(string.Join("; ", later));
        _evaluator.WriteLog();
        return Errors.NotLast(later);
    }

    public void TellUncheckedVariables(string key)
    {
        Log.AddUncheckedVariables(key);
        _evaluator.WriteLog();
    }

    public void TellForeignKey(string key) => TellForeignKey(key, _plain.ReadFinal(key));

    // A text such as "~{...}" is no expression of this package, so nobody misses its result.
    private void TellForeignKey(string key, RawValue raw)
    {
        if (raw.Text is not { } text || !_evaluator.CallsKnownFunction(text))
            return;

        Log.AddForeignKey(key);
        _evaluator.WriteLog();
    }

    public override bool TryGet(string key, out string? value)
    {
        CheckIsLast();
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
        if (raw.Preset is null && !NeedsReplacing(raw) && !IsDefault(raw))
            return false;
        if (raw.Preset is null && _foreign.Has(key, raw))
        {
            TellForeignKey(key, raw);
            return false;
        }

        value = raw.Text is null ? null : _evaluator.Evaluate(key, raw, values);
        return true;
    }

    public override IEnumerable<string> GetChildKeys(IEnumerable<string> earlierKeys, string? parentPath)
    {
        var keys = earlierKeys.Concat(PresetSection.Children(_options.Defaults, parentPath));
        if (PresetKey is null || IsOutsideOfPresets(parentPath) || ChoosePreset() is not { } preset)
            return base.GetChildKeys(keys, parentPath);

        var parentInPreset = Presets.KeyOf(preset.Name, parentPath);
        var added = _plain.ProvidersBefore.SelectMany(provider => PresetSection.Children(provider, parentInPreset));
        return base.GetChildKeys(keys.Concat(added), parentPath);
    }

    public override void Load() => Forget();

    // The setter of the configuration calls every provider; the real ones keep the value.
    public override void Set(string key, string? value) => Forget();

    public override string ToString() => $"DragoAnt.Configuration.Expressions ({Mode})";

    private void Forget()
    {
        _presets.Forget();
        _foreign.Forget();
    }

    private bool TryGetChoice(string key, out string? value)
    {
        var raw = _plain.ReadBefore(key);
        value = NeedsReplacing(raw) || IsDefault(raw) ? _presets.ReadChoice(key, raw) : null;
        return value is not null;
    }

    // No source has a default, so nobody else can answer the read.
    private static bool IsDefault(RawValue raw) => raw.Provider is VariableDefaults;

    // Of two providers in one chain the last one has seen all presets, and it was asked first.
    private bool IsOutsideOfPresets(string? key) =>
        (key is not null && Presets.Contains(key))
        || _providers().SkipWhile(provider => provider != this).Skip(1).Any(provider => provider is ExpressionConfigurationProvider);

    private static bool NeedsReplacing(RawValue raw) => raw.Text is { } text && TemplateParser.NeedsParsing(text);
}
