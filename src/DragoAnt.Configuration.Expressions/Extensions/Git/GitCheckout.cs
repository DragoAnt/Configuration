namespace DragoAnt.Configuration.Expressions;

/// <summary>The branch and the worktree of one extension instance, each read once.</summary>
internal sealed class GitCheckout
{
    private const string BranchVariable = "DA_EXPRESSIONS_GIT_BRANCH";

    private readonly ReadOnce _branch = new();
    private readonly ReadOnce _worktree = new();

    public string? Branch(ExpressionContext context) => _branch.Get(() =>
        Environment.GetEnvironmentVariable(BranchVariable) is { Length: > 0 } branch
            ? branch
            : Read(context, root => GitHeadReader.ReadBranch(root, gitFolder => AskGit(context, gitFolder))));

    public string? Worktree(ExpressionContext context) => _worktree.Get(() => Read(context, GitHeadReader.ReadWorktree));

    private static string? Read(ExpressionContext context, Func<string, string?> read)
    {
        var root = context.RequireContentRoot();
        if (!Path.IsPathFullyQualified(root))
            throw context.Fail("the content root is not an absolute path.", "set o.ContentRoot to an absolute path.");

        try
        {
            return read(root);
        }
        catch (GitFormatException error)
        {
            throw context.Fail(error.Message, error.Fix);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw context.Fail(
                "a file of the repository cannot be read.",
                "run 'git status' in the folder of the project, and give this user the right to read the .git folder.");
        }
    }

    // The exit code of symbolic-ref is not 0 for a detached HEAD, but also when git cannot read the repository.
    private static string? AskGit(ExpressionContext context, string gitFolder)
    {
        var repository = $"--git-dir={gitFolder}";
        if (context.RunCommand("git", repository, "symbolic-ref", "HEAD") is { } reference)
            return reference;
        if (context.RunCommand("git", repository, "rev-parse", "--verify", "--quiet", "HEAD") is not null)
            return null;

        throw context.Fail(
            "git cannot read the repository, which uses the reftable format.",
            "install git 2.45 or later, and run 'git status' in the folder of the project.");
    }

    private sealed class ReadOnce
    {
        private readonly object _gate = new();
        private Kept? _kept;

        public string? Get(Func<string?> read)
        {
            lock (_gate)
                return (_kept ??= new(read())).Value;
        }

        private sealed record Kept(string? Value);
    }
}
