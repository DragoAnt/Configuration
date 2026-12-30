using System.Runtime.CompilerServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Keeps git away from the repository and the settings of the developer, for this process and what it starts.</summary>
internal static class GitIsolation
{
    private static readonly string[] Variables =
        ["GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR", "GIT_INDEX_FILE", "DA_EXPRESSIONS_GIT_BRANCH"];

    [ModuleInitializer]
    internal static void Start()
    {
        foreach (var name in Variables)
            Environment.SetEnvironmentVariable(name, null);

        var settings = Path.GetTempFileName();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => File.Delete(settings);
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", settings);
        Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
    }
}
