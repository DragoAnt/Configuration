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
