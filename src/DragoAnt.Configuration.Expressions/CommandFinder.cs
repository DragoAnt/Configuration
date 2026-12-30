namespace DragoAnt.Configuration.Expressions;

internal static class CommandFinder
{
    private const UnixFileMode AnyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    public static string? Find(string name, string? path)
    {
        // No file has such a name, and .NET Framework throws for it.
        if (name.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            return null;
        if (Path.IsPathFullyQualified(name))
            return AbsolutePaths(name).FirstOrDefault(file => !IsBatch(file) && File.Exists(file));
        if (Path.GetFileName(name) != name || IsBatch(name))
            return null;

        var names = FileNames(name);
        return Folders(path)
            .SelectMany(folder => names.Select(file => Path.Join(folder, file)))
            .FirstOrDefault(CanRun);
    }

    private static string[] AbsolutePaths(string file) =>
        OperatingSystem.IsWindows() && !Path.HasExtension(file) ? [.. Programs(file), file] : [file];

    // A relative folder in PATH would mean the current folder, which can belong to somebody else.
    private static IEnumerable<string> Folders(string? path) => (path ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(folder => OperatingSystem.IsWindows() ? folder.Trim('"') : folder)
        .Where(Path.IsPathFullyQualified);

    // PATHEXT also has scripts, which only a shell can start.
    private static string[] FileNames(string name) =>
        !OperatingSystem.IsWindows() || Path.GetExtension(name).ToUpperInvariant() is ".COM" or ".EXE"
            ? [name]
            : Programs(name);

    private static string[] Programs(string name) => [name + ".com", name + ".exe"];

    private static bool CanRun(string file) =>
        File.Exists(file) && (OperatingSystem.IsWindows() || (File.GetUnixFileMode(file) & AnyExecute) != 0);

    // Arguments of a batch file are read again by cmd.exe, so they are not safe; Windows also ignores last dots and spaces.
    private static bool IsBatch(string file) =>
        Path.GetExtension(file.TrimEnd('.', ' ')).ToUpperInvariant() is ".CMD" or ".BAT";
}
