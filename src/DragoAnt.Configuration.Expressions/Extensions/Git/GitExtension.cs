namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads the branch and the worktree of the git repository that has the content root.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/git/"/></remarks>
/// <example><code>o.AddExtension&lt;GitExtension&gt;(git => git.AddFunc("stand", ctx => ctx.Branch.Replace('/', '-')));</code></example>
public sealed class GitExtension : ExpressionExtension<GitContext>
{
    private readonly GitCheckout _checkout = new();

    /// <inheritdoc/>
    protected override bool ShowsResults => true;

    /// <inheritdoc/>
    protected override GitContext CreateContext(ExpressionContext context) => new(context, _checkout);

    /// <inheritdoc/>
    protected internal override void AddBuiltInFunctions() =>
        AddFunc(Names.Branch, ctx => ctx.Branch)
            .AddFunc(Names.Worktree, ctx => ctx.Worktree)
            .AddFunc(Names.Port, GitPort.Find);

    /// <summary>The names of the functions as they are written in a value.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/"/></remarks>
    /// <example><code>git.AddFallback(GitExtension.Names.Branch, ctx => "main");</code></example>
    public static class Names
    {
        /// <summary>Gives the current branch: <c>~{branch}</c>.</summary>
        /// <remarks>
        /// <see href="https://dragoant.github.io/Configuration/git/#branch"/>,
        /// special characters: <see href="https://dragoant.github.io/Configuration/formats/"/>
        /// </remarks>
        /// <example><code>"Main": "Server=db;Database=~{branch ?? main | conn}"</code></example>
        public const string Branch = "branch";

        /// <summary>Gives the name of the worktree, and no value in the main checkout: <c>~{worktree}</c>.</summary>
        /// <remarks><see href="https://dragoant.github.io/Configuration/git/#worktree"/></remarks>
        /// <example><code>"Queue": "orders-~{worktree ?? main}"</code></example>
        public const string Worktree = "worktree";

        /// <summary>Gives the base in the main checkout, and another port in each worktree: <c>~{port(5000)}</c>.</summary>
        /// <remarks><see href="https://dragoant.github.io/Configuration/git/#port"/></remarks>
        /// <example><code>"Urls": "http://localhost:~{port(5000)}"</code></example>
        public const string Port = "port";
    }
}
