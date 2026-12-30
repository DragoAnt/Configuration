using System.Diagnostics;
using System.Globalization;
using System.Reflection;

namespace DragoAnt.Configuration.Expressions.Tests;

internal static class Probe
{
    public const string Name = "CommandProbe";

    public static string Folder { get; } = Path.GetFullPath(typeof(Probe).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "CommandProbeFolder")
        .Value!);

    public static string File { get; } = Path.Combine(Folder, OperatingSystem.IsWindows() ? $"{Name}.exe" : Name);

    public static async Task<int> ReadProcessId(string file, CancellationToken cancellation)
    {
        for (var i = 0; i < 600; i++)
        {
            try
            {
                var text = await System.IO.File.ReadAllTextAsync(file, cancellation);
                if (int.TryParse(text, CultureInfo.InvariantCulture, out var id))
                    return id;
            }
            catch (IOException)
            {
                // The command has not written the file yet.
            }

            await Task.Delay(50, cancellation);
        }

        throw new TimeoutException("The command did not start.");
    }

    public static async Task WaitForEnd(int id, CancellationToken cancellation)
    {
        for (var i = 0; i < 100 && IsRunning(id); i++)
            await Task.Delay(50, cancellation);
        IsRunning(id).Should().BeFalse();
    }

    public static async Task Stop(int id, CancellationToken cancellation)
    {
        if (!IsRunning(id))
            return;

        using var process = Process.GetProcessById(id);
        process.Kill();
        await process.WaitForExitAsync(cancellation);
    }

    /// <summary>For a time limit that can end before a cold machine has started the program.</summary>
    public static async Task StopIfStarted(string file, CancellationToken cancellation)
    {
        int id;
        try
        {
            id = await ReadProcessId(file, cancellation);
        }
        catch (TimeoutException)
        {
            return;
        }

        await Stop(id, cancellation);
    }

    public static bool IsRunning(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

internal sealed class TempFolder : IDisposable
{
    /// <param name="isShort">On Unix the path of a named pipe has a limit, 104 bytes on macOS, and the temp folder there is long.</param>
    public TempFolder(bool isShort = false) => Path = isShort && !OperatingSystem.IsWindows()
        ? Directory.CreateDirectory(
            $"/tmp/da-{Guid.NewGuid().ToString("N")[..8]}",
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute).FullName
        : Directory.CreateTempSubdirectory("expressions-").FullName;

    public string Path { get; }

    public string Add(string name)
    {
        var file = System.IO.Path.Combine(Path, name);
        File.WriteAllText(file, "");
        return file;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
