using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Presets;

/// <summary>The section that has all presets, by name.</summary>
internal sealed class PresetSection(string path)
{
    /// <summary>Would separate several presets, so no name and no choice has it.</summary>
    public const string Separator = ",";

    public string Path => path;

    public bool Contains(string key) => SourceKeys.IsIn(path, key);

    public string KeyOf(string preset, string? key) => key is null ? $"{path}:{preset}" : $"{path}:{preset}:{key}";

    /// <summary>The key that a key in this section changes; null for the section and for a preset itself.</summary>
    public string? FindKeyInPreset(string key)
    {
        var end = key.Length > path.Length ? key.IndexOf(':', path.Length + 1) : -1;
        return end < 0 ? null : key[(end + 1)..];
    }

    public static HashSet<string> Children(IConfigurationProvider provider, string? key) =>
        new(provider.GetChildKeys([], key), StringComparer.OrdinalIgnoreCase);
}
