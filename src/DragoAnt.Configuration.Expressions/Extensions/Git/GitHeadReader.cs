// Repository lookup adapted from dotnet/sourcelink (https://github.com/dotnet/sourcelink), MIT, Copyright (c) .NET Foundation and Contributors. See THIRD-PARTY-NOTICES.md.

namespace DragoAnt.Configuration.Expressions;

internal static class GitHeadReader
{
    private const string LinkPrefix = "gitdir: ";
    private const string ReferencePrefix = "ref:";
    private const string AnyReference = "refs/";
    private const string BranchReference = "refs/heads/";
    private const string ReftableReference = "refs/heads/.invalid";

    /// <summary>Returns the branch or null; git is asked for the reference of HEAD, with the git folder, only when the repository uses reftable.</summary>
    public static string? ReadBranch(string startFolder, Func<string, string?> askGit)
    {
        if (Find(startFolder) is not { } repository || IsCommit(repository.Head))
            return null;

        var reference = repository.Head.StartsWith(ReferencePrefix, StringComparison.Ordinal)
            ? repository.Head[ReferencePrefix.Length..].TrimStart()
            : "";
        if (reference == ReftableReference)
            reference = askGit(repository.Folder);
        if (reference is null)
            return null;

        if (!reference.StartsWith(AnyReference, StringComparison.Ordinal) || reference == BranchReference)
            throw new GitFormatException("the HEAD file has a wrong format.", "run 'git status' in the folder of the project, and repair the repository.");

        return reference.StartsWith(BranchReference, StringComparison.Ordinal) ? reference[BranchReference.Length..] : null;
    }

    /// <summary>Returns the name that git gave the worktree, or null in a main checkout and in a submodule.</summary>
    public static string? ReadWorktree(string startFolder) =>
        Find(startFolder) is { } repository && File.Exists(CommonLink(repository.Folder))
            ? Path.GetFileName(repository.Folder)
            : null;

    public static bool HasRepository(string startFolder) => Find(startFolder) is not null;

    // Git knows only the real path of a folder, so the folders above a link come second.
    private static Repository? Find(string startFolder)
    {
        var folder = Path.GetFullPath(startFolder);
        return FindAbove(RealPath.Of(folder)) ?? FindAbove(folder);
    }

    private static Repository? FindAbove(string startFolder)
    {
        for (var folder = startFolder; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            var path = Path.Combine(folder, ".git");
            if (File.Exists(path))
                return Follow(path, folder);
            if ((Open(path) ?? OpenBare(folder)) is { } repository)
                return repository;
        }

        return null;
    }

    // Git stops here with an error; it does not look for another repository above.
    private static Repository Follow(string file, string folder)
    {
        var text = File.ReadAllText(file).TrimEnd('\r', '\n');
        if (!text.StartsWith(LinkPrefix, StringComparison.Ordinal) || text.Contains('\0'))
            throw new GitFormatException("the .git file has a wrong format.", "run 'git status' in the folder of the project, and create the checkout again.");

        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(text[LinkPrefix.Length..], folder));
        return Open(target) ?? throw new GitFormatException(
            "the .git file points to a folder that is not a repository.",
            "run 'git worktree repair' in the main checkout, or 'git submodule update --init' for a submodule.");
    }

    private static Repository? Open(string gitFolder) =>
        ReadText(HeadFile(gitFolder)) is { } head && FindCommonFolder(gitFolder) is not null
            ? new(gitFolder, head)
            : null;

    // Any folder can have a file "HEAD", so the folders that git needs are checked too.
    private static Repository? OpenBare(string folder) =>
        File.Exists(HeadFile(folder))
        && FindCommonFolder(folder) is { } common
        && Directory.Exists(Path.Combine(common, "objects"))
        && Directory.Exists(Path.Combine(common, "refs"))
            ? Open(folder)
            : null;

    private static string? FindCommonFolder(string gitFolder)
    {
        var link = ReadText(CommonLink(gitFolder));
        if (link is null)
            return gitFolder;
        if (link.Contains('\0'))
            return null;

        var common = Path.GetFullPath(link, gitFolder);
        return Directory.Exists(common) ? common : null;
    }

    private static string HeadFile(string gitFolder) => Path.Combine(gitFolder, "HEAD");

    private static string CommonLink(string gitFolder) => Path.Combine(gitFolder, "commondir");

    private static string? ReadText(string file)
    {
        if (Directory.Exists(file))
            return null;

        try
        {
            return File.ReadAllText(file).TrimEnd();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static bool IsCommit(string head) => head.Length is 40 or 64 && head.All(char.IsAsciiHexDigit);

    private sealed record Repository(string Folder, string Head);
}
