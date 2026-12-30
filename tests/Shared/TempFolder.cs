namespace DragoAnt.Configuration.Expressions.Tests;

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
