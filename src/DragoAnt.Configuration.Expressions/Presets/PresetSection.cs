using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Presets;

/// <summary>The top section that has all presets, by name.</summary>
internal static class PresetSection
{
    public const string Name = "Presets";

    public static bool Contains(string key) =>
        key.StartsWith(Name, StringComparison.OrdinalIgnoreCase)
        && (key.Length == Name.Length || key[Name.Length] == ':');

    public static string KeyOf(string preset, string? key) => key is null ? $"{Name}:{preset}" : $"{Name}:{preset}:{key}";

    public static HashSet<string> Children(IConfigurationProvider provider, string key) =>
        new(provider.GetChildKeys([], key), StringComparer.OrdinalIgnoreCase);
}
