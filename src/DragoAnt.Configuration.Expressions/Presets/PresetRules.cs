using System.Globalization;
using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Presets;

/// <summary>A key where .NET would keep a rest of the values below the preset.</summary>
internal sealed record PresetProblem(string Key, Func<ExpressionException> Error);

/// <summary>Finds a list over a longer list and an empty value over a section.</summary>
internal sealed class PresetRules
{
    private readonly PresetSection _section;
    private readonly string _preset;
    private readonly IReadOnlyList<IConfigurationProvider> _providers;
    private readonly List<PresetProblem> _problems = [];

    private PresetRules(PresetSection section, string preset, IReadOnlyList<IConfigurationProvider> providers) =>
        (_section, _preset, _providers) = (section, preset, providers);

    public static IReadOnlyList<PresetProblem> FindProblems(
        PresetSection section,
        string preset,
        IReadOnlyList<IConfigurationProvider> providers)
    {
        var rules = new PresetRules(section, preset, providers);
        for (var index = 0; index < providers.Count; index++)
        {
            foreach (var key in SourceKeys.Walk(rules.KeysBelow(index, null), key => rules.KeysBelow(index, key)))
                rules.Check(index, key);
        }

        return rules._problems;
    }

    private IEnumerable<string> KeysBelow(int index, string? parent) =>
        PresetSection.Children(_providers[index], _section.KeyOf(_preset, parent))
            .Select(child => parent is null ? child : ConfigurationPath.Combine(parent, child))
            .Where(key => !_section.Contains(key));

    private void Check(int index, string key)
    {
        var provider = _providers[index];
        var presetKey = _section.KeyOf(_preset, key);
        var children = PresetSection.Children(provider, presetKey);
        if (children.Count == 0)
        {
            if (provider.TryGet(presetKey, out var text) && string.IsNullOrEmpty(text) && ChildrenBelow(index, key).Count > 0)
                _problems.Add(new(key, () => Errors.PresetEmpty(key, SourceOf(provider))));
            return;
        }

        if (LengthOf(children) is { } length && LengthOf(ChildrenBelow(index, key)) is { } below && below > length)
            _problems.Add(new(key, () => Errors.PresetList(key, SourceOf(provider), length, below)));
    }

    private HashSet<string> ChildrenBelow(int index, string key)
    {
        var children = PresetSection.Children(_providers[index], key);
        foreach (var provider in _providers.Take(index))
        {
            children.UnionWith(PresetSection.Children(provider, key));
            children.UnionWith(PresetSection.Children(provider, _section.KeyOf(_preset, key)));
        }

        return children;
    }

    // A section can have numbers as names, such as 404, so only 0, 1, 2 without a gap is a list.
    private static int? LengthOf(HashSet<string> children) =>
        children.Count > 0
        && Enumerable.Range(0, children.Count).All(index => children.Contains(index.ToString(CultureInfo.InvariantCulture)))
            ? children.Count
            : null;

    private string SourceOf(IConfigurationProvider provider) => new RawValue(null, provider, _preset).Source;
}
