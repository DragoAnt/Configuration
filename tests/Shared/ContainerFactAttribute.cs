using System.Runtime.CompilerServices;
using DotNet.Testcontainers.Configurations;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A test that needs Linux containers: skipped where there are none, but it must run on the Linux CI.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class ContainerFactAttribute : FactAttribute
{
#if RUNS_CONTAINERS
    private static bool RunsInThisTarget => true;
#else
    private static bool RunsInThisTarget => false;
#endif

    private static readonly Lazy<bool> HasLinuxContainers = new(FindLinuxContainers);

    public ContainerFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!RunsInThisTarget)
            Skip = "Containers are slow, so they run in fewer targets; see RUNS_CONTAINERS in the project.";
        else if (!MustRun && !HasLinuxContainers.Value)
            Skip = "Needs Docker with Linux containers.";
    }

    private static bool MustRun => OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("CI") == "true";

    private static bool FindLinuxContainers()
    {
        try
        {
            using var docker = TestcontainersSettings.OS.DockerEndpointAuthConfig.GetDockerClientBuilder().Build();
            return docker.System.GetVersionAsync().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult().Os == "linux";
        }
        catch (Exception)
        {
            return false;
        }
    }
}
