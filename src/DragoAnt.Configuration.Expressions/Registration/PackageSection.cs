using DragoAnt.Configuration.Expressions.Presets;

namespace DragoAnt.Configuration.Expressions.Registration;

/// <summary>The one section with everything that the package reads for itself; no other code builds its keys.</summary>
internal sealed class PackageSection(string name)
{
    public const string DefaultName = "ConfigurationExpressions";
    public const string GitBranch = "GitBranch";

    public string Vars { get; } = $"{name}:Vars";

    /// <summary>The key that chooses the preset when the application names no other one.</summary>
    public string Preset { get; } = $"{name}:Preset";

    public PresetSection Presets { get; } = new($"{name}:Presets");

    public string KeyOf(string setting) => $"{name}:{setting}";

    public static bool IsValid(string name) => !name.Split(':').Any(string.IsNullOrWhiteSpace);
}
