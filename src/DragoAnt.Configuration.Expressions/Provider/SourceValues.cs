using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Hosting;
using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Presets;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Provider;

/// <summary>The raw values of the sources; a value of the preset has the place of the source it is written in.</summary>
internal sealed class SourceValues(
    ExpressionOptions options,
    IConfigurationProvider owner,
    Func<IEnumerable<IConfigurationProvider>> providers,
    ChosenPreset? preset = null) : IRawValues
{
    public string? Preset => preset?.Name;

    public bool RemembersReads => false;

    public IEnumerable<string> VariableNames
    {
        get
        {
            var vars = options.Section.Vars;
            var names = Providers.SelectMany(provider => SourceKeys.WithTextIn(provider, vars));
            if (preset is not null)
                names = names.Concat(ProvidersBefore.SelectMany(provider => SourceKeys.WithTextIn(provider, Presets.KeyOf(preset.Name, vars))));

            var usage = VariableUsage.In(options.Section, Providers);
            return names.Where(name => !usage.Hides(name));
        }
    }

    private PresetSection Presets => options.Section.Presets;

    // After a second call of AddExpressions the chain can have two of our providers: a result must not be read as raw text.
    public IEnumerable<IConfigurationProvider> ProvidersBefore =>
        providers().TakeWhile(provider => provider != owner).Where(IsSource).Prepend(options.Defaults);

    /// <summary>All sources that this provider knows; a source after the expressions counts for the choice too.</summary>
    public IEnumerable<IConfigurationProvider> Providers => ProvidersBefore.Concat(ProvidersAfter);

    private IEnumerable<IConfigurationProvider> ProvidersAfter =>
        providers().SkipWhile(provider => provider != owner).Where(IsSource);

    public SourceValues With(ChosenPreset chosen) => new(options, owner, providers, chosen);

    public RawValue ReadBefore(string key)
    {
        var presetKey = preset is null || Presets.Contains(key) ? null : Presets.KeyOf(preset.Name, key);
        if (presetKey is not null)
            preset!.ThrowProblemOf(key);

        foreach (var provider in ProvidersBefore.Reverse())
        {
            if (presetKey is not null && provider.TryGet(presetKey, out var text))
                return new(text, provider, preset!.Name);
            if (provider.TryGet(key, out text))
                return new(text, provider);
        }

        return default;
    }

    public RawValue ReadFinal(string key)
    {
        var raw = ReadAfter(key) ?? ReadBefore(key);
        if (options.PresetKey is not null
            && Presets.Contains(key)
            && raw.Text is { } text
            && TemplateParser.NeedsParsing(text))
        {
            throw Errors.PresetText(key, raw.Source);
        }

        return raw;
    }

    // The configuration itself reads a later source without the preset, so config() does the same.
    private RawValue? ReadAfter(string key)
    {
        foreach (var provider in ProvidersAfter.Reverse())
        {
            if (provider.TryGet(key, out var text))
                return new(text, provider);
        }

        return null;
    }

    private static bool IsSource(IConfigurationProvider provider) => provider is not ExpressionConfigurationProvider;
}
