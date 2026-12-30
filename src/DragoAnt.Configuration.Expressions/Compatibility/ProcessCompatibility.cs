using System.Diagnostics;

namespace DragoAnt.Configuration.Expressions;

internal static class ProcessCompatibility
{
    /// <summary>The method of .NET; .NET Framework does not have it.</summary>
    internal static Action<Process, bool>? KillOfRuntime { get; } =
        typeof(Process).GetMethod(nameof(Process.Kill), [typeof(bool)])?.CreateDelegate(typeof(Action<Process, bool>)) as Action<Process, bool>;

    public static void Kill(this Process process, bool entireProcessTree)
    {
        if (KillOfRuntime is { } kill)
            kill(process, entireProcessTree);
        else
            Polyfills.Polyfill.Kill(process, entireProcessTree);
    }

    public static bool WaitForExit(this Process process, TimeSpan limit) => process.WaitForExit((int)limit.TotalMilliseconds);
}
