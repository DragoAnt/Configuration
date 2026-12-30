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

    public NameCheck(ExpressionOptions options, IEnumerable<IConfigurationProvider> providers, ForeignKeys foreign)
    {
        _options = options;
        _foreign = foreign;
        _usage = new(options.Section);
        if (options.PresetKey is { } presetKey)
            _usage.AddKey(presetKey);
        foreach (var provider in SourcesOf(providers).Prepend(options.Defaults))
            Read(provider, null);
    }

    public string? KeyWithComputedName => _usage.KeyWithComputedName;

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

    public IEnumerable<ExpressionException> FindUnusedVariables()
    {
        var names = Sort(_usage.ShownNames.Concat(_options.Registry.Variables.Select(variable => variable.Name)));
        return
            from found in _keys.OrderBy(found => found.Key, ConfigurationKeyComparer.Instance)
            let name = Section.FindVariable(found.Key)
            where name is not null && !_usage.Uses(name) && _options.Registry.FindVariable(name) is null
            select Errors.UnknownVariable(found.Key, SourceOf(found.Provider), NearName.Find(name, names), names);
    }

    // An inner configuration hides the names of its files. One with its own expressions has its own names.
    private static IEnumerable<IConfigurationProvider> SourcesOf(IEnumerable<IConfigurationProvider> providers) =>
        providers.SelectMany(provider => provider switch
        {
            ExpressionConfigurationProvider => [],
            ChainedConfigurationProvider { Configuration: IConfigurationRoot inner } =>
                inner.Providers.Any(each => each is ExpressionConfigurationProvider) ? [] : SourcesOf(inner.Providers),
            _ => (IEnumerable<IConfigurationProvider>)[provider],
        });

    private void Read(IConfigurationProvider provider, string? parent)
    {
        foreach (var child in PresetSection.Children(provider, parent))
        {
            var key = parent is null ? child : ConfigurationPath.Combine(parent, child);
            if (!_foreign.Contains(key) && TryGet(provider, key, out var text))
            {
                _usage.AddText(key, text ?? "");
                if (Section.FindInnerKey(key) is { } inner)
                    _keys.Add(new(key, inner, provider));
            }

            Read(provider, key);
        }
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

    private sealed record FoundKey(string Key, string Inner, IConfigurationProvider Provider);
}
