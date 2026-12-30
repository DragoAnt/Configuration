using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions;

/// <summary>What a function can use while it runs; each call of a function gets a new one.</summary>
/// <remarks>
/// It does not say which key is read, because one result is used for all keys:
/// <see href="https://dragoant.github.io/Configuration/functions/#context"/>
/// </remarks>
/// <example><code>o.AddFunc("stand", ctx => ctx.RunCommand("contoso", "stand"));</code></example>
public class ExpressionContext
{
    private readonly Func<string, string?>? _readSetting;

    internal ExpressionContext(string? contentRoot, CancellationToken cancellationToken, Func<string, string?>? readSetting = null)
    {
        ContentRoot = contentRoot;
        CancellationToken = cancellationToken;
        _readSetting = readSetting;
    }

    /// <summary>Copies a context into the context of an extension, with the same content root and the same token.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/#context"/></remarks>
    /// <example><code>public sealed class ContosoContext(ExpressionContext context) : ExpressionContext(context);</code></example>
    protected ExpressionContext(ExpressionContext context)
        : this(context.ContentRoot, context.CancellationToken, context._readSetting)
    {
    }

    /// <summary>The folder of the application as it was set, or null when nobody set it.</summary>
    /// <remarks>
    /// It is not checked: it can be a relative path or a folder that does not exist. A host sets it:
    /// <see href="https://dragoant.github.io/Configuration/environments/#content-root"/>
    /// </remarks>
    /// <example><code>o.AddFunc("root", ctx => ctx.ContentRoot);</code></example>
    public string? ContentRoot { get; }

    /// <summary>Cancelled when the time for the function is over; pass it to everything that waits.</summary>
    /// <remarks>
    /// A function that ignores it is not stopped. A fallback in code gets a new token with the same time:
    /// <see href="https://dragoant.github.io/Configuration/functions/#timeout"/>
    /// </remarks>
    /// <example><code>o.AddFunc("wait", ctx => { ctx.CancellationToken.ThrowIfCancellationRequested(); return ""; });</code></example>
    public CancellationToken CancellationToken { get; }

    /// <summary>Returns the content root; when it is null or empty, the function fails with an error that says how to set it.</summary>
    /// <remarks>
    /// It does not check that the folder exists:
    /// <see href="https://dragoant.github.io/Configuration/environments/#content-root"/>
    /// </remarks>
    /// <example><code>var path = Path.Combine(ctx.RequireContentRoot(), "contoso.txt");</code></example>
    public string RequireContentRoot() =>
        string.IsNullOrEmpty(ContentRoot) ? throw Errors.ContentRootNotSet() : ContentRoot;

    /// <summary>Returns the value of a variable as <c>~{var(name)}</c> does, or null when nothing has a value for it.</summary>
    /// <remarks>
    /// Its expressions are replaced, and the default of <see cref="ExpressionOptions.AddVar"/> counts. Declare every variable that a function
    /// reads with <c>AddVar</c>: the check of the names sees a read only when the function runs:
    /// <see href="https://dragoant.github.io/Configuration/functions/#context"/>
    /// </remarks>
    /// <example><code>o.AddFunc("server", ctx => ctx.ReadVariable("Db:Host"));</code></example>
    public string? ReadVariable(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return PackageSection.IsValid(name) ? ReadSetting(PackageSection.SettingOfVariable(name)) : throw Errors.BadVariableName(name);
    }

    /// <summary>Reads a setting in the section of the package, with its expressions replaced.</summary>
    internal string? ReadSetting(string name) => _readSetting?.Invoke(name);

    /// <summary>Runs the tool of a store; without the tool this machine cannot use the store.</summary>
    internal T WithTool<T>(string command, string fix, Func<T> run)
    {
        try
        {
            return run();
        }
        catch (ExpressionException error) when (Errors.IsCommandNotFound(error))
        {
            throw Unavailable($"the command '{command}' is not found.", fix);
        }
    }

    internal string RequireExistingContentRoot()
    {
        var root = RequireContentRoot();
        if (!Path.IsPathFullyQualified(root))
            throw Errors.ContentRootNotAbsolute();
        return Directory.Exists(root) ? root : throw Errors.ContentRootMissing(root);
    }

    /// <summary>Makes an exception that ends the function without a value, as <c>return null</c> does; throw it.</summary>
    /// <remarks>
    /// Then the fallback counts, and without a fallback it is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#no-value"/>
    /// </remarks>
    /// <example><code>throw ctx.NoValue();</code></example>
    public Exception NoValue() => new NoValueException();

    /// <summary>Makes an exception that ends the function with your own error text; throw it.</summary>
    /// <remarks>
    /// Both texts are shown, so they must not contain a secret. The text after <c>??</c> does not hide the error, unless the extension
    /// allows it. An empty text throws <see cref="ArgumentException"/>:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fail"/>
    /// </remarks>
    /// <example><code>throw ctx.Fail("the contoso store is locked.", "unlock it and try again.");</code></example>
    public Exception Fail(string problem, string fix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(problem);
        ArgumentException.ThrowIfNullOrWhiteSpace(fix);
        return Errors.FunctionStopped(problem, fix);
    }

    /// <summary>Makes an exception that says that this machine cannot use the store at all; throw it.</summary>
    /// <remarks>
    /// For a tool that is not installed or a login that nobody made. It is a failure as with <see cref="Fail"/>, with the code
    /// <c>store-unavailable</c>, so a program can ask for the login or skip a test. A store that is locked or refuses is not this case:
    /// <see href="https://dragoant.github.io/Configuration/functions/#unavailable"/>
    /// </remarks>
    /// <example><code>throw ctx.Unavailable("the contoso tool is not installed.", "install it, then restart the terminal.");</code></example>
    public Exception Unavailable(string problem, string fix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(problem);
        ArgumentException.ThrowIfNullOrWhiteSpace(fix);
        return Errors.StoreUnavailable(problem, fix);
    }

    /// <summary>Runs a command without a shell and returns its output without the last line break, or null when the exit code is not 0.</summary>
    /// <remarks>
    /// The command runs in the content root and is stopped at the timeout. A command that is not found, more than 16 MB of output and
    /// output that is not UTF-8 are errors. A .cmd or .bat file is not started:
    /// <see href="https://dragoant.github.io/Configuration/functions/#commands"/>
    /// </remarks>
    /// <example><code>var user = ctx.RunCommand("git", "config", "user.name");</code></example>
    public string? RunCommand(string fileName, params string[] arguments)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        return CommandRunner.Run(this, fileName, arguments);
    }
}
