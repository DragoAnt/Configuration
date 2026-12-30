namespace DragoAnt.Configuration.Expressions;

/// <summary>What a function can use while it runs.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/functions/#context"/></remarks>
/// <example><code>o.AddFunc("stand", ctx => ctx.RunCommand("contoso", "stand"));</code></example>
public class ExpressionContext
{
    internal ExpressionContext(string? contentRoot, CancellationToken cancellationToken)
    {
        ContentRoot = contentRoot;
        CancellationToken = cancellationToken;
    }

    /// <summary>Copies a context into the context of an extension.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/#context"/></remarks>
    /// <example><code>public sealed class ContosoContext(ExpressionContext context) : ExpressionContext(context);</code></example>
    protected ExpressionContext(ExpressionContext context)
        : this(context.ContentRoot, context.CancellationToken)
    {
    }

    /// <summary>The folder of the application, when it is known.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/environments/#content-root"/></remarks>
    /// <example><code>o.AddFunc("root", ctx => ctx.ContentRoot);</code></example>
    public string? ContentRoot { get; }

    /// <summary>Cancelled when the time for the function is over.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#timeout"/></remarks>
    /// <example><code>o.AddFunc("wait", ctx => { ctx.CancellationToken.ThrowIfCancellationRequested(); return ""; });</code></example>
    public CancellationToken CancellationToken { get; }

    /// <summary>Returns the content root, or fails with the way to set it.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/environments/#content-root"/></remarks>
    /// <example><code>var path = Path.Combine(ctx.RequireContentRoot(), "contoso.txt");</code></example>
    public string RequireContentRoot() =>
        string.IsNullOrEmpty(ContentRoot) ? throw Errors.ContentRootNotSet() : ContentRoot;

    internal string RequireExistingContentRoot()
    {
        var root = RequireContentRoot();
        if (!Path.IsPathFullyQualified(root))
            throw Fail("the content root is not an absolute path.", "set o.ContentRoot to an absolute path.");
        return Directory.Exists(root) ? root : throw Errors.ContentRootMissing(root);
    }

    /// <summary>Ends the function without a value, so the fallback is used.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#no-value"/></remarks>
    /// <example><code>throw ctx.NoValue();</code></example>
    public Exception NoValue() => new NoValueException();

    /// <summary>Ends the function with an error that shows both texts, so they must not contain a secret.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#fail"/></remarks>
    /// <example><code>throw ctx.Fail("the contoso store is locked.", "unlock it and try again.");</code></example>
    public Exception Fail(string problem, string fix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(problem);
        ArgumentException.ThrowIfNullOrWhiteSpace(fix);
        return Errors.FailedByAuthor(problem, fix);
    }

    /// <summary>Runs a command and returns its output, or null when the exit code is not 0; a command that is not found is an error, and a .cmd or .bat file is not started.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#commands"/></remarks>
    /// <example><code>var user = ctx.RunCommand("git", "config", "user.name");</code></example>
    public string? RunCommand(string fileName, params string[] arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        return CommandRunner.Run(this, fileName, arguments);
    }
}
