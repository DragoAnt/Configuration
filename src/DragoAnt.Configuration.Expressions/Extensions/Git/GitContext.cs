namespace DragoAnt.Configuration.Expressions;

/// <summary>What a function of the git extension can use while it runs.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/git/#context"/></remarks>
/// <example><code>git.AddFunc("stand", ctx => ctx.Branch.Replace('/', '-'));</code></example>
public sealed class GitContext
{
    private readonly GitCheckout _checkout;

    internal GitContext(ExpressionContext expression, GitCheckout checkout)
    {
        Expression = expression;
        _checkout = checkout;
    }

    /// <summary>The current branch; without one the function ends without a value.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/#branch"/></remarks>
    /// <example><code>git.AddFunc("stand", ctx => ctx.Branch);</code></example>
    public string Branch => _checkout.Branch(Expression) ?? throw Expression.NoValue();

    /// <summary>The context of the engine, with the content root and the commands.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#context"/></remarks>
    /// <example><code>git.AddFunc("author", ctx => ctx.Expression.RunCommand("git", "config", "user.name"));</code></example>
    public ExpressionContext Expression { get; }

    internal string? Worktree => _checkout.Worktree(Expression);
}
