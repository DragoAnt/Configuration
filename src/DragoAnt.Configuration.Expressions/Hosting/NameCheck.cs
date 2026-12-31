using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Presets;
using DragoAnt.Configuration.Expressions.Provider;
using DragoAnt.Configuration.Expressions.Registration;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Hosting;

/// <summary>Compares the names in the section of the package with the known ones, in all sources and all presets.</summary>
internal sealed class NameCheck
{
    private readonly ExpressionOptions _options;
    private readonly ForeignKeys _foreign;
    private readonly VariableUsage _usage;
    private readonly List<FoundKey> _keys = [];
    private readonly List<IConfigurationProvider> _withPresets = [];
    private readonly List<(string Key, IConfigurationProvider Provider)> _presetTexts = [];

    public NameCheck(ExpressionOptions options, IEnumerable<IConfigurationProvider> providers, ForeignKeys foreign)
    {
        _options = options;
        _foreign = foreign;
        _usage = new(options.Section);
        if (options.PresetKey is { } presetKey)
            _usage.AddKey(presetKey);
        foreach (var provider in SourcesOf(providers).Prepend(options.Defaults))
            Read(provider);
    }

    public string? KeyWithComputedName => _usage.KeyWithComputedName;

    /// <summary>Adds the keys that the values have read, also inside of a function.</summary>
    public void AddReads(IEnumerable<string> keys, IEnumerable<ComputedRead> computed)
    {
        foreach (var key in keys)
            _usage.AddKey(key);
        foreach (var read in computed.OrderBy(read => read.Key, ConfigurationKeyComparer.Instance))
            _usage.AddComputedKey(read.Key, read.ComputedKey);
    }

    private PackageSection Section => _options.Section;

    public IEnumerable<ExpressionException> FindUnknownSettings()
    {
        List<string> known = [.. PackageSection.Settings];
        if (_options.PresetKey is { } presetKey && Section.FindInnerKey(presetKey) is { } inner)
            known.Add(FirstPart(inner));
        IReadOnlyList<string> names = Sort(known);

        return _keys
            .Select(found => (Name: FirstPart(found.Inner), found.Key, found.Inner, found.Provider))
            .Where(found => !names.Contains(found.Name, StringComparer.OrdinalIgnoreCase))
            .Select(found => (found.Name, Key: found.Key[..^(found.Inner.Length - found.Name.Length)], found.Provider))
            .GroupBy(found => (found.Key.ToUpperInvariant(), found.Provider))
            .Select(same => same.First())
            .OrderBy(found => found.Key, ConfigurationKeyComparer.Instance)
            .Select(found => Errors.UnknownSetting(found.Key, SourceOf(found.Provider), NearName.Find(found.Name, names), names));
    }

    /// <summary>Names that would look like several presets; a wrong name is a mistake also when nobody chooses it.</summary>
    public IEnumerable<ExpressionException> FindPresetNamesWithComma() =>
        from provider in _options.PresetKey is null ? [] : _withPresets
        from name in PresetSection.Children(provider, Section.Presets.Path).Order(ConfigurationKeyComparer.Instance)
        where name.Contains(PresetSection.Separator, StringComparison.Ordinal)
        select Errors.PresetNameWithComma(Section.Presets.KeyOf(name, null), SourceOf(provider));

    /// <summary>A text on the section of the presets or on a preset, often the choice with a typo in its key.</summary>
    public IEnumerable<ExpressionException> FindPresetTexts() => _options.PresetKey is not { } presetKey
        ? []
        : _presetTexts
            .OrderBy(found => found.Key, ConfigurationKeyComparer.Instance)
            .Select(found => Errors.PresetSectionWithText(found.Key, SourceOf(found.Provider), presetKey));

    /// <summary>A choice and presets that nothing reads; an empty choice chooses nothing, so it is no mistake.</summary>
    public IEnumerable<ExpressionException> FindKeysWithoutPresets()
    {
        // A list has a key for each of its values, and it is one mistake.
        var choices = _keys
            .Where(found => found.HasText && !string.Equals(found.Key, _options.PresetKey, StringComparison.OrdinalIgnoreCase))
            .Select(found => (found.Key, found.Provider, Below: PackageSection.FindLengthBelowPreset(found.Inner)))
            .Where(found => found.Below is not null)
            .Select(found => (Key: found.Key[..^found.Below!.Value], found.Provider))
            .GroupBy(found => (found.Key.ToUpperInvariant(), found.Provider))
            .Select(same => same.First());
        if (_options.PresetKey is null)
        {
            return choices.Select(found => Errors.PresetsOff(found.Key, SourceOf(found.Provider)))
                .Concat(_withPresets.Select(provider => Errors.PresetsOff(Section.Presets.Path, SourceOf(provider))));
        }

        return string.Equals(_options.PresetKey, Section.Preset, StringComparison.OrdinalIgnoreCase)
            ? []
            : choices.Select(found => Errors.OtherPresetKey(found.Key, SourceOf(found.Provider), _options.PresetKey));
    }

    public IEnumerable<ExpressionException> FindUnusedVariables()
    {
        var names = Sort(_usage.ShownNames.Concat(_options.Registry.Variables.Select(variable => variable.Name)));
        return
            from found in _keys.OrderBy(found => found.Key, ConfigurationKeyComparer.Instance)
            let name = Section.FindVariable(found.Key)
            where name is not null && !_usage.Uses(name) && _options.Registry.FindVariable(name) is null
            select Errors.UnusedVariable(found.Key, SourceOf(found.Provider), NearName.Find(name, names), names);
    }

    // An inner configuration hides the names of its files. One with its own expressions has its own names.
    internal static IEnumerable<IConfigurationProvider> SourcesOf(IEnumerable<IConfigurationProvider> providers) =>
        providers.SelectMany(provider => provider switch
        {
            ExpressionConfigurationProvider => [],
            ChainedConfigurationProvider { Configuration: IConfigurationRoot inner } =>
                inner.Providers.Any(each => each is ExpressionConfigurationProvider) ? [] : SourcesOf(inner.Providers),
            _ => (IEnumerable<IConfigurationProvider>)[provider],
        });

    private void Read(IConfigurationProvider provider)
    {
        var hasPresets = false;
        foreach (var key in SourceKeys.Of(provider))
        {
            if (_foreign.Contains(key) || !TryGet(provider, key, out var text))
                continue;

            _usage.AddText(key, text ?? "");
            var isInPresets = Section.Presets.Contains(key);
            hasPresets |= isInPresets && (key.Length > Section.Presets.Path.Length || !string.IsNullOrEmpty(text));
            if (isInPresets && !string.IsNullOrEmpty(text) && Section.Presets.FindKeyInPreset(key) is null)
                _presetTexts.Add((key, provider));
            if (isInPresets && _options.PresetKey is null)
                continue;

            if (Section.FindInnerKey(key) is { } inner)
                _keys.Add(new(key, inner, provider, !string.IsNullOrEmpty(text)));
        }

        if (hasPresets)
            _withPresets.Add(provider);
    }

    // A part of another configuration can have expressions of its own; the check of the values shows their errors.
    internal static bool TryGet(IConfigurationProvider provider, string key, out string? text)
    {
        try
        {
            return provider.TryGet(key, out text);
        }
        catch (ExpressionException)
        {
            text = null;
            return false;
        }
    }

    private static string FirstPart(string key) => key.Split(':')[0];

    private static List<string> Sort(IEnumerable<string> names) =>
        [.. names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name, StringComparer.OrdinalIgnoreCase)];

    private static string SourceOf(IConfigurationProvider provider) => new RawValue(null, provider).Source;

    private sealed record FoundKey(string Key, string Inner, IConfigurationProvider Provider, bool HasText);
}
