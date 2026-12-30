namespace DragoAnt.Configuration.Expressions;

/// <summary>The rules of .NET for full paths.</summary>
internal static class PathCompatibility
{
    private static readonly bool IsWindows = Path.DirectorySeparatorChar == '\\';

    extension(Path)
    {
        public static bool IsPathFullyQualified(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            if (!IsWindows)
                return path.StartsWith('/');
            if (path.Length < 2)
                return false;
            return IsSeparator(path[0])
                ? path[1] == '?' || IsSeparator(path[1])
                : path.Length > 2 && HasDrive(path) && IsSeparator(path[2]);
        }

        public static string GetFullPath(string path, string basePath)
        {
            ArgumentNullException.ThrowIfNull(path);
            if (!Path.IsPathFullyQualified(basePath))
                throw new ArgumentException("The base path is not a full path.", nameof(basePath));

            var full = Path.IsPathFullyQualified(path) ? path : Join(path, basePath);
            try
            {
                return Path.GetFullPath(full);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException && !full.Contains('\0'))
            {
                // .NET Framework refuses characters like '|' already here, .NET only when the file is opened.
                return full;
            }
        }
    }

    private static string Join(string path, string basePath)
    {
        if (path.Length == 0)
            return basePath;
        if (IsWindows && IsSeparator(path[0]))
            return Path.Join(Path.GetPathRoot(basePath), path[1..]);
        if (IsWindows && HasDrive(path))
        {
            return HasDrive(basePath) && char.ToUpperInvariant(path[0]) == char.ToUpperInvariant(basePath[0])
                ? Path.Join(basePath, path[2..])
                : path.Insert(2, "\\");
        }

        return Path.Join(basePath, path);
    }

    private static bool HasDrive(string path) => path.Length > 1 && char.IsAsciiLetter(path[0]) && path[1] == ':';

    private static bool IsSeparator(char character) => character is '\\' or '/';
}
