// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Adapted from GitRepository.cs in https://github.com/dotnet/sourcelink,
// commit ec081bf5b321455c0778c96ae3d620a03e670dc0. See THIRD-PARTY-NOTICES.md.

namespace DragoAnt.Configuration.Expressions;

internal static class GitHeadReader
{
    private const string LinkPrefix = "gitdir: ";
    private const string ReferencePrefix = "ref:";
    private const string AnyReference = "refs/";
    private const string BranchReference = "refs/heads/";
    private const string ReftableBranch = ".invalid";

    /// <summary>Returns the branch or null; git is asked, with the git folder, only when the repository uses reftable.</summary>
    public static string? ReadBranch(string startFolder, Func<string, string?> askGit)
    {
        if (Find(startFolder) is not { } repository || IsCommit(repository.Head))
            return null;

        var reference = repository.Head.StartsWith(ReferencePrefix, StringComparison.Ordinal)
            ? repository.Head[ReferencePrefix.Length..].TrimStart()
            : "";
        if (!reference.StartsWith(AnyReference, StringComparison.Ordinal))
            throw new GitFormatException("the HEAD file has a wrong format.", "run 'git status' in the folder of the project, and repair the repository.");
        if (!reference.StartsWith(BranchReference, StringComparison.Ordinal))
            return null;

        var branch = reference[BranchReference.Length..];
        return branch == ReftableBranch ? askGit(repository.Folder) : branch;
    }

    /// <summary>Returns the name that git gave the worktree, or null in a main checkout and in a submodule.</summary>
    public static string? ReadWorktree(string startFolder) =>
        Find(startFolder) is { } repository && File.Exists(Path.Combine(repository.Folder, "commondir"))
            ? Path.GetFileName(repository.Folder)
            : null;

    private static Repository? Find(string startFolder)
    {
        for (var folder = Path.GetFullPath(startFolder); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            var path = Path.Combine(folder, ".git");
            if (File.Exists(path))
                return Follow(path, folder);
            if (ReadHead(path) is { } head)
                return new(path, head);
        }

        return null;
    }

    private static Repository Follow(string file, string folder)
    {
        var text = File.ReadAllText(file).TrimEnd('\r', '\n');
        if (!text.StartsWith(LinkPrefix, StringComparison.Ordinal))
            throw new GitFormatException("the .git file has a wrong format.", "run 'git status' in the folder of the project, and create the checkout again.");

        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(text[LinkPrefix.Length..], folder));
        return ReadHead(target) is { } head
            ? new(target, head)
            : throw new GitFormatException(
                "the .git file points to a folder that is not a repository.",
                "run 'git worktree repair' in the main checkout, or 'git submodule update --init' for a submodule.");
    }

    private static string? ReadHead(string gitFolder)
    {
        try
        {
            return File.ReadAllText(Path.Combine(gitFolder, "HEAD")).TrimEnd();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static bool IsCommit(string head) => head.Length is 40 or 64 && head.All(char.IsAsciiHexDigit);

    private readonly record struct Repository(string Folder, string Head);
}
