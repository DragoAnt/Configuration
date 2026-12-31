using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;

namespace DragoAnt.Configuration.Expressions.Provider;

/// <summary>Knows the sources of .NET by their names, because their packages are not a dependency of this one.</summary>
internal static class SourceKind
{
    private const string Root = "Microsoft.Extensions.Configuration";
    private const string Variables = $"{Root}.EnvironmentVariables.EnvironmentVariablesConfiguration";
    private const string CommandLine = $"{Root}.CommandLine.CommandLineConfiguration";
    private const string PrefixStart = " Prefix: '";

    /// <summary>Says if the source only reads memory, arguments or variables, so that building it once more has no effect.</summary>
    public static bool IsHarmless(IConfigurationSource source) =>
        source is MemoryConfigurationSource || source.GetType().FullName is $"{Variables}Source" or $"{CommandLine}Source";

    public static bool IsCommandLine(IConfigurationProvider provider) => Find(provider, $"{CommandLine}Provider") is not null;

    /// <summary>Says if the provider reads the file with this path; only its text tells the path without a package reference.</summary>
    public static bool IsFile(IConfigurationProvider provider, string path) =>
        Find(provider, $"{Root}.FileConfigurationProvider") is not null
        && $"{provider}".IndexOf($"'{path}'", StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>Says if the provider has all variables of the process.</summary>
    /// <remarks>When the prefix is hidden the provider does not count, because a key with a prefix must be replaced.</remarks>
    public static bool IsWholeEnvironment(IConfigurationProvider provider) =>
        Find(provider, $"{Variables}Provider") is not null && !HidesPrefix(provider) && PrefixOf(provider) is null;

    /// <summary>Says if the provider reads variables and nobody can know their prefix: before version 6 its text never has it.</summary>
    public static bool HidesPrefix(IConfigurationProvider provider) =>
        Find(provider, $"{Variables}Provider") is { } type && type.Assembly.GetName().Version is not { Major: >= 6 };

    /// <summary>The prefix of the variables that the provider reads, or null.</summary>
    public static string? PrefixOf(IConfigurationProvider provider)
    {
        if (Find(provider, $"{Variables}Provider") is null)
            return null;

        // Only the text tells the prefix without a private member or a package reference, and it can also have an empty one.
        var text = $"{provider}";
        var start = text.IndexOf(PrefixStart, StringComparison.Ordinal);
        var prefix = start < 0 ? "" : text[(start + PrefixStart.Length)..].TrimEnd('\'');
        return prefix.Length == 0 ? null : prefix;
    }

    private static Type? Find(IConfigurationProvider provider, string name)
    {
        for (var type = provider.GetType(); type is not null; type = type.BaseType)
        {
            if (type.FullName == name)
                return type;
        }

        return null;
    }
}
