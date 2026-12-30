using DragoAnt.Configuration.Expressions.Presets;

namespace DragoAnt.Configuration.Expressions.Registration;

/// <summary>The one section with everything that the package reads for itself; no other code builds its keys.</summary>
internal sealed class PackageSection(string name)
{
    public const string DefaultName = "ConfigurationExpressions";
    public const string GitBranch = "GitBranch";

    private const string VarsName = "Vars";
    private const string PresetName = "Preset";
    private const string PresetsName = "Presets";

    /// <summary>The names that a key directly in the section can have.</summary>
    public static IReadOnlyList<string> Settings { get; } = [GitBranch, PresetName, PresetsName, VarsName];

    public string Vars { get; } = $"{name}:{VarsName}";

    /// <summary>The key that chooses the preset when the application names no other one.</summary>
    public string Preset { get; } = $"{name}:{PresetName}";

    public PresetSection Presets { get; } = new($"{name}:{PresetsName}");

    public string KeyOf(string setting) => $"{name}:{setting}";

    /// <summary>The setting that has the value of a variable.</summary>
    public static string SettingOfVariable(string variable) => $"{VarsName}:{variable}";

    /// <summary>The length of the part below the key that chooses the preset, such as an index of a list; null for every other key.</summary>
    public static int? FindLengthBelowPreset(string innerKey) =>
        string.Equals(innerKey, PresetName, StringComparison.OrdinalIgnoreCase) || After(PresetName, innerKey) is not null
            ? innerKey.Length - PresetName.Length
            : null;

    /// <summary>The part of a key after this section, also when the section is in a preset; null for a key outside of it.</summary>
    public string? FindInnerKey(string key) =>
        (Presets.Contains(key) ? Presets.FindKeyInPreset(key) : key) is { } own ? After(name, own) : null;

    /// <summary>The name of the variable that has this key, also in a preset; null for every other key.</summary>
    public string? FindVariable(string key) => FindInnerKey(key) is { } inner ? After(VarsName, inner) : null;

    public static bool IsValid(string name) => !name.Split(':').Any(string.IsNullOrWhiteSpace);

    private static string? After(string parent, string key) =>
        key.Length > parent.Length && key[parent.Length] == ':' && key.StartsWith(parent, StringComparison.OrdinalIgnoreCase)
            ? key[(parent.Length + 1)..]
            : null;
}
