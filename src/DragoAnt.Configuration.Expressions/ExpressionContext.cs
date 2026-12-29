namespace DragoAnt.Configuration.Expressions;

/// <summary>What a function knows about the value it is replacing.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/functions/#context"/></remarks>
/// <example><code>o.AddFunc("stand", ctx => ctx.Key.StartsWith("Db:") ? "abc-50" : null);</code></example>
public class ExpressionContext
{
    internal ExpressionContext(string key, string? contentRoot, CancellationToken cancellationToken)
    {
        Key = key;
        ContentRoot = contentRoot;
        CancellationToken = cancellationToken;
    }

    /// <summary>Copies a context into the context of an extension.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/#context"/></remarks>
    /// <example><code>public sealed class ContosoContext(ExpressionContext context) : ExpressionContext(context);</code></example>
    protected ExpressionContext(ExpressionContext context)
        : this(context.Key, context.ContentRoot, context.CancellationToken)
    {
    }

    /// <summary>The configuration key of the value.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#context"/></remarks>
    /// <example><code>o.AddFunc("key", ctx => ctx.Key);</code></example>
    public string Key { get; }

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
        string.IsNullOrEmpty(ContentRoot) ? throw Errors.ContentRootNotSet(Key) : ContentRoot;

    /// <summary>Ends the function without a value, so the fallback is used.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#no-value"/></remarks>
    /// <example><code>throw ctx.NoValue();</code></example>
    public Exception NoValue() => new NoValueException();

    /// <summary>Runs a command and returns its output, or null when it fails.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#commands"/></remarks>
    /// <example><code>var user = ctx.RunCommand("git", "config", "user.name");</code></example>
    public string? RunCommand(string fileName, params string[] arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        return CommandRunner.Run(fileName, arguments, CancellationToken);
    }
}
