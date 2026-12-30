using System.Net;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>What the tests use and .NET Framework does not have. The build adds this file only for net48.</summary>
internal static class FrameworkCompatibility
{
    extension(TimeSpan)
    {
        public static TimeSpan operator *(TimeSpan time, double factor) =>
            TimeSpan.FromTicks((long)Math.Round(time.Ticks * factor));

        public static TimeSpan operator /(TimeSpan time, double divisor) =>
            TimeSpan.FromTicks((long)Math.Round(time.Ticks / divisor));
    }

    extension(Directory)
    {
        public static DirectoryInfo CreateDirectory(string path, UnixFileMode mode) => throw OnlyOnUnix($"{path} with {mode}");
    }

    extension(Environment)
    {
        public static bool IsPrivilegedProcess => throw OnlyOnUnix("the user root");
    }

    extension(HttpClient)
    {
        public static IWebProxy DefaultProxy
        {
            get => WebRequest.DefaultWebProxy;
            set => WebRequest.DefaultWebProxy = value;
        }
    }

    extension(Task task)
    {
        public bool Wait(TimeSpan timeout, CancellationToken cancellationToken) =>
            task.Wait((int)timeout.TotalMilliseconds, cancellationToken);
    }

    private static PlatformNotSupportedException OnlyOnUnix(string what) => new($"Only the tests for Unix need it: {what}.");
}
