using System.Runtime.CompilerServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Keeps git away from the repository and the settings of the developer, for this process and what it starts.</summary>
internal static class GitIsolation
{
    [ModuleInitializer]
    internal static void Start()
    {
        foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>())
        {
            if (name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase))
                Environment.SetEnvironmentVariable(name, null);
        }

        Environment.SetEnvironmentVariable("DA_EXPRESSIONS_GIT_BRANCH", null);

        var settings = Path.GetTempFileName();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => File.Delete(settings);
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", settings);
        Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
        Environment.SetEnvironmentVariable("GIT_CEILING_DIRECTORIES", Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    }
}
