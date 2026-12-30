using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Presets;

/// <summary>The section that has all presets, by name.</summary>
internal sealed class PresetSection(string path)
{
    public string Path => path;

    public bool Contains(string key) =>
        key.StartsWith(path, StringComparison.OrdinalIgnoreCase)
        && (key.Length == path.Length || key[path.Length] == ':');

    public string KeyOf(string preset, string? key) => key is null ? $"{path}:{preset}" : $"{path}:{preset}:{key}";

    public static HashSet<string> Children(IConfigurationProvider provider, string key) =>
        new(provider.GetChildKeys([], key), StringComparer.OrdinalIgnoreCase);
}
