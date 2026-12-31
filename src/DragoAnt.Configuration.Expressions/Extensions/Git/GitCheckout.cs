using System.Text.RegularExpressions;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions;

/// <summary>The branch, the last commit and the worktree of one extension instance, each read once.</summary>
internal sealed class GitCheckout
{
    // Git sets them for its hooks, and then the command would read the repository of the hook.
    private static readonly (string, string?)[] WithoutHook =
    [
        ("GIT_DIR", null), ("GIT_COMMON_DIR", null), ("GIT_WORK_TREE", null), ("GIT_INDEX_FILE", null), ("GIT_OBJECT_DIRECTORY", null),
        ("GIT_ALTERNATE_OBJECT_DIRECTORIES", null),
    ];

    private readonly ReadOnce _branch = new();
    private readonly ReadOnce _worktree = new();
    private readonly ReadOnce _subject = new();

    // The setting can call functions, so it is read outside of the lock.
    public string? Branch(ExpressionContext context) =>
        context.ReadSetting(PackageSection.GitBranch) is { Length: > 0 } branch
            ? branch
            : _branch.Get(() => Read(context, root => GitHeadReader.ReadBranch(root, gitFolder => AskGit(context, gitFolder))));

    public string? Ticket(ExpressionContext context, TicketFinder tickets)
    {
        // Before the branch is read, so that the mistake is found on every branch.
        if (tickets.MissesProjects)
            throw Errors.TicketProjectsMissing();
        if (Branch(context) is not { } branch)
            return null;

        try
        {
            if (tickets.InBranch(branch) is { } ticket)
                return ticket;
            return tickets.ReadsCommit && Subject(context) is { } subject ? tickets.InSubject(subject) : null;
        }
        catch (RegexMatchTimeoutException error)
        {
            throw context.Fail(
                $"the match of TicketPattern took longer than {Errors.Seconds(error.MatchTimeout)} s.",
                "write a simpler pattern, without a repetition inside a repetition such as (a+)+.");
        }
    }

    public string? Worktree(ExpressionContext context) => _worktree.Get(() => Read(context, GitHeadReader.ReadWorktree));

    private string? Subject(ExpressionContext context) => _subject.Get(() => Read(context, root =>
    {
        // The settings of the user can put a check of the signature before the text, and write it in another encoding.
        if (RunGit(context, "-c", "log.showSignature=false", "log", "-1", "--format=%s", "--encoding=UTF-8") is { } subject)
            return subject;

        // 1 says that there is no commit yet; for a repository of another user it is 128, as for every other failure.
        return !GitHeadReader.HasRepository(root)
            || CommandRunner.RunWithExitCode(context, "git", ["rev-parse", "--verify", "--quiet", "HEAD"], WithoutHook).ExitCode == 1
                ? null
                : throw context.Fail(
                    "git cannot read the last commit.",
                    "run 'git log -1' in the folder of the project: it prints the reason, for example that the folder belongs to another user.");
    }));

    private static string? Read(ExpressionContext context, Func<string, string?> read)
    {
        var root = context.RequireExistingContentRoot();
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
        if (RunGit(context, repository, "symbolic-ref", "HEAD") is { } reference)
            return reference;
        if (RunGit(context, repository, "rev-parse", "--verify", "--quiet", "HEAD") is not null)
            return null;

        throw context.Fail(
            "git cannot read the repository, which uses the reftable format.",
            "install git 2.45 or later, and run 'git status' in the folder of the project.");
    }

    private static string? RunGit(ExpressionContext context, params string[] arguments) =>
        CommandRunner.Run(context, "git", arguments, WithoutHook);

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
