namespace DragoAnt.Configuration.Expressions;

/// <summary>What a function of the git extension can use while it runs.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/git/#context"/></remarks>
/// <example><code>git.AddFunc("stand", ctx => ctx.Branch.Replace('/', '-'));</code></example>
public sealed class GitContext
{
    private readonly GitCheckout _checkout;
    private readonly TicketFinder _tickets;

    internal GitContext(ExpressionContext expression, GitCheckout checkout, TicketFinder tickets)
    {
        Expression = expression;
        _checkout = checkout;
        _tickets = tickets;
    }

    /// <summary>The current branch, never null: without a branch the function ends without a value.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/#branch"/></remarks>
    /// <example><code>git.AddFunc("stand", ctx => ctx.Branch);</code></example>
    public string Branch => _checkout.Branch(Expression) ?? throw Expression.NoValue();

    /// <summary>The id of the task as it is written, or null when there is no ticket or no branch.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/#ticket"/></remarks>
    /// <example><code>git.AddFunc("stand", ctx => ctx.Ticket is { } id ? $"feature-{id.ToLowerInvariant()}" : null);</code></example>
    public string? Ticket => _checkout.Ticket(Expression, _tickets);

    /// <summary>The context of the engine, with the content root and the commands.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#context"/></remarks>
    /// <example><code>git.AddFunc("author", ctx => ctx.Expression.RunCommand("git", "config", "user.name"));</code></example>
    public ExpressionContext Expression { get; }

    internal string? Worktree => _checkout.Worktree(Expression);
}
