using System.Diagnostics;

namespace DragoAnt.Configuration.Expressions;

internal static class CommandIsolation
{
    /// <summary>Ends the command with the application on Windows and gives it no other open handles; only .NET 11 can do both.</summary>
    public static void Isolate(this ProcessStartInfo start)
    {
#if NET11_0_OR_GREATER
        start.InheritedHandles = [];
        if (OperatingSystem.IsWindows())
            start.KillOnParentExit = true;
#endif
    }
}
