using System.Runtime.CompilerServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Keeps git away from the repository and the settings of the developer, for this process and what it starts.</summary>
internal static class GitIsolation
{
    /// <summary>A variable of git, or a setting of the package.</summary>
    internal static bool IsOfDeveloper(string name) =>
        name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("ConfigurationExpressions__", StringComparison.OrdinalIgnoreCase);

    [ModuleInitializer]
    internal static void Start()
    {
        foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>())
        {
            if (IsOfDeveloper(name))
                Environment.SetEnvironmentVariable(name, null);
        }

        var settings = Path.GetTempFileName();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => File.Delete(settings);
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", settings);
        Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
        Environment.SetEnvironmentVariable("GIT_CEILING_DIRECTORIES", Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    }
}
