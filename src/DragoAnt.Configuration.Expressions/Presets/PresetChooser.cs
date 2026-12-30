using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Provider;
using DragoAnt.Configuration.Expressions.Registration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace DragoAnt.Configuration.Expressions.Presets;

internal sealed record ChosenPreset(string Name, IReadOnlyList<PresetProblem> Problems)
{
    public void ThrowProblemOf(string key)
    {
        foreach (var problem in Problems)
        {
            if (key.StartsWith(problem.Key, StringComparison.OrdinalIgnoreCase)
                && (key.Length == problem.Key.Length || key[problem.Key.Length] == ':'))
            {
                throw problem.Error();
            }
        }
    }
}

/// <summary>Finds the chosen preset for each read; only its check is kept, until a source changes.</summary>
internal sealed class PresetChooser(ExpressionOptions options, SourceValues plain, TemplateEvaluator evaluator)
{
    private Checked? _last;
    private int _version;

    private PresetSection Section => options.Section.Presets;

    public void Forget() => Interlocked.Increment(ref _version);

    public ChosenPreset? Choose(string presetKey)
    {
        var raw = plain.ReadFinal(presetKey);
        if (string.IsNullOrEmpty(raw.Text))
            return null;

        var values = new ChoiceValues(plain, presetKey, raw);
        var name = evaluator.Evaluate(presetKey, raw, values);
        if (name.Length == 0)
            return null;

        IConfigurationProvider[] providers = [.. plain.ProvidersBefore];
        var preset = Find(name, providers) ?? throw UnknownPreset(presetKey, raw, name, NamesIn(providers));

        foreach (var key in values.ReadKeys)
        {
            var presetValueKey = Section.KeyOf(preset.Name, key);
            if (providers.FirstOrDefault(provider => provider.TryGet(presetValueKey, out _)) is { } changing)
                throw Errors.PresetReadsItself(presetKey, new RawValue(null, changing, preset.Name).Source);
        }

        return preset;
    }

    /// <summary>The value of the key that chooses, as the choice itself reads it.</summary>
    public string ReadChoice(string presetKey, RawValue raw) =>
        evaluator.Evaluate(presetKey, raw, new ChoiceValues(plain, presetKey, raw));

    // A name that is near to a result would tell something about the result.
    private static ExpressionException UnknownPreset(string presetKey, RawValue raw, string name, IReadOnlyList<string> names) =>
        Errors.UnknownPreset(presetKey, raw.Source, TemplateParser.NeedsParsing(raw.Text!) ? null : NearName.Find(name, names), names);

    private ChosenPreset? Find(string name, IConfigurationProvider[] providers)
    {
        var version = Volatile.Read(ref _version);
        var section = Section;
        if (Volatile.Read(ref _last) is { } last && last.IsFor(section, name, version, providers))
            return last.Preset;

        // The tokens come before the values, so a change during the check is seen by the next read.
        IChangeToken[] tokens = [.. providers.Select(provider => provider.GetReloadToken())];
        var declared = NamesIn(providers).FirstOrDefault(each => string.Equals(each, name, StringComparison.OrdinalIgnoreCase));
        if (declared is null)
            return null;

        var preset = new ChosenPreset(declared, PresetRules.FindProblems(section, declared, providers));
        Volatile.Write(ref _last, new(section, preset, version, providers, tokens));
        return preset;
    }

    private IReadOnlyList<string> NamesIn(IEnumerable<IConfigurationProvider> providers) =>
    [
        .. providers
            .SelectMany(provider => PresetSection.Children(provider, Section.Path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(ConfigurationKeyComparer.Instance),
    ];

    private sealed record Checked(
        PresetSection Section,
        ChosenPreset Preset,
        int Version,
        IConfigurationProvider[] Providers,
        IChangeToken[] Tokens)
    {
        public bool IsFor(PresetSection section, string name, int version, IConfigurationProvider[] providers) =>
            Section == section
            && Version == version
            && string.Equals(Preset.Name, name, StringComparison.OrdinalIgnoreCase)
            && Providers.SequenceEqual(providers)
            && !Tokens.Any(token => token.HasChanged);
    }

    /// <summary>The values without a preset; it remembers what the choice read.</summary>
    private sealed class ChoiceValues(SourceValues plain, string presetKey, RawValue raw) : IRawValues
    {
        public List<string> ReadKeys { get; } = [presetKey];

        public bool RemembersReads => true;

        public string? Preset => throw Errors.PresetReadsItself(presetKey, raw.Source);

        public RawValue ReadFinal(string key)
        {
            ReadKeys.Add(key);
            return plain.ReadFinal(key);
        }
    }
}
