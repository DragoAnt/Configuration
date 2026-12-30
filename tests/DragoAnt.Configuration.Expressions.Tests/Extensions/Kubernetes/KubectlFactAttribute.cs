using System.Runtime.CompilerServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A test that needs kubectl: skipped where it is missing, but it must run on the Linux CI.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class KubectlFactAttribute : FactAttribute
{
    public KubectlFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!MustRun && CommandFinder.Find("kubectl", Environment.GetEnvironmentVariable("PATH")) is null)
            Skip = "Needs kubectl.";
    }

    private static bool MustRun => OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("CI") == "true";
}
