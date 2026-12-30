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
    public string Path { get; } = Directory.CreateTempSubdirectory("expressions-").FullName;

    public string Add(string name)
    {
        var file = System.IO.Path.Combine(Path, name);
        File.WriteAllText(file, "");
        return file;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
