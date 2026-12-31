namespace DragoAnt.Configuration.Expressions;

/// <summary>The path of a folder without links, also when only a folder above it is a link.</summary>
internal static class RealPath
{
    // As Linux counts; two links can also point to each other.
    private const int MostLinks = 40;

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    public static string Of(string fullPath)
    {
        var links = 0;
        var waiting = new Stack<string>();
        var folder = Open(fullPath, waiting);
        while (waiting.Count > 0)
        {
            folder = Path.Combine(folder, waiting.Pop());
            if (TargetOf(folder) is not { } target)
                continue;
            if (++links > MostLinks)
                return fullPath;
            folder = Open(target, waiting);
        }

        return folder;
    }

    /// <summary>Returns the root, and puts the names below it before the ones that wait.</summary>
    private static string Open(string path, Stack<string> waiting)
    {
        var root = Path.GetPathRoot(path)!;
        foreach (var name in path[root.Length..].Split(Separators, StringSplitOptions.RemoveEmptyEntries).Reverse())
            waiting.Push(name);
        return root;
    }

    private static string? TargetOf(string folder)
    {
        try
        {
            return Directory.ResolveLinkTarget(folder, returnFinalTarget: false)?.FullName;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // This user may open the folder below it, but not ask what it is.
            return null;
        }
    }
}
