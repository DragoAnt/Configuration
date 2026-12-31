namespace DragoAnt.Configuration.Expressions;

/// <summary>What a function of the git extension can use while it runs: also the branch, the ticket and the worktree.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/git/#context"/></remarks>
/// <example><code>git.AddFunc("stand", ctx => ctx.Branch?.Replace('/', '-'));</code></example>
public sealed class GitContext : ExpressionContext
{
    private readonly GitCheckout _checkout;
    private readonly TicketFinder _tickets;

    internal GitContext(ExpressionContext context, GitCheckout checkout, TicketFinder tickets)
        : base(context)
    {
        _checkout = checkout;
        _tickets = tickets;
    }

    /// <summary>The current branch, or null on a detached <c>HEAD</c> and without a repository.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/#branch"/></remarks>
    /// <example><code>git.AddFunc("stand", ctx => ctx.Branch);</code></example>
    public string? Branch => _checkout.Branch(this);

    /// <summary>The id of the task as it is written, or null when there is no ticket or no branch.</summary>
    /// <remarks>
    /// As <c>~{ticket}</c>, it is an error when <see cref="GitExtension.TicketProjects"/> is needed and empty:
    /// <see href="https://dragoant.github.io/Configuration/git/#ticket"/>
    /// </remarks>
    /// <example><code>git.AddFunc("stand", ctx => ctx.Ticket is { } id ? $"feature-{id.ToLowerInvariant()}" : null);</code></example>
    public string? Ticket => _checkout.Ticket(this, _tickets);

    /// <summary>The name of the worktree, or null in the main checkout, in a submodule and without a repository.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/#worktree"/></remarks>
    /// <example><code>git.AddFunc("stand", ctx => ctx.Worktree ?? "main");</code></example>
    public string? Worktree => _checkout.Worktree(this);
}
