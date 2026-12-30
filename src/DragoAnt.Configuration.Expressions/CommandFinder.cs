namespace DragoAnt.Configuration.Expressions;

internal static class CommandFinder
{
    private const string DefaultExtensions = ".COM;.EXE";

    private const UnixFileMode AnyExecute = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    public static string? Find(string name, string? path, string? extensions)
    {
        if (Path.IsPathFullyQualified(name))
            return !IsBatch(name) && File.Exists(name) ? name : null;
        if (Path.GetFileName(name) != name)
            return null;

        var names = FileNames(name, extensions).Where(file => !IsBatch(file)).ToList();
        return Folders(path)
            .SelectMany(folder => names.Select(file => Path.Combine(folder, file)))
            .FirstOrDefault(CanRun);
    }

    // A relative folder in PATH would mean the current folder, which can belong to somebody else.
    private static IEnumerable<string> Folders(string? path) => (path ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(folder => OperatingSystem.IsWindows() ? folder.Trim('"') : folder)
        .Where(Path.IsPathFullyQualified);

    private static IEnumerable<string> FileNames(string name, string? extensions)
    {
        if (!OperatingSystem.IsWindows())
            return [name];

        var known = (string.IsNullOrWhiteSpace(extensions) ? DefaultExtensions : extensions)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return known.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)
            ? [name]
            : known.Select(extension => name + extension);
    }

    private static bool CanRun(string file) =>
        File.Exists(file) && (OperatingSystem.IsWindows() || (File.GetUnixFileMode(file) & AnyExecute) != 0);

    // Arguments of a batch file are read again by cmd.exe, so they are not safe; Windows also ignores last dots and spaces.
    private static bool IsBatch(string file) =>
        Path.GetExtension(file.TrimEnd('.', ' ')).ToUpperInvariant() is ".CMD" or ".BAT";
}
