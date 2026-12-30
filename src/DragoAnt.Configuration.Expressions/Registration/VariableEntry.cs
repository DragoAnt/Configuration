using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Registration;

/// <summary>A variable that code declared.</summary>
internal sealed record VariableEntry(string Name, string Description, string? Default, string Owner);

/// <summary>The defaults of the declared variables, as the lowest source: every other source wins.</summary>
internal sealed class VariableDefaults : ConfigurationProvider
{
    public VariableDefaults(PackageSection section, IEnumerable<VariableEntry> variables)
    {
        foreach (var variable in variables.Where(variable => variable.Default is not null))
            Data[$"{section.Vars}:{variable.Name}"] = variable.Default;
    }

    public override string ToString() => "the default of AddVar";
}
