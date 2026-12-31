using System.Text.RegularExpressions;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions;

/// <summary>The branch, the last commit and the worktree of one extension instance, each read once.</summary>
internal sealed class GitCheckout
{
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

    private string? Subject(ExpressionContext context) => _subject.Get(() =>
    {
        // Without it the command would run in the folder of git itself.
        context.RequireExistingContentRoot();
        return context.RunCommand("git", "log", "-1", "--format=%s");
    });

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
