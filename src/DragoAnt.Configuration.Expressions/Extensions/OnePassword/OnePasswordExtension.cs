namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads secrets from 1Password with its command-line tool <c>op</c>.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/1password/#the-first-value"/></remarks>
/// <example><code>o.AddExtension&lt;OnePasswordExtension&gt;();</code></example>
public sealed class OnePasswordExtension : ExpressionExtension<ExpressionContext>
{
    private const string Command = "op";
    private const string ReferenceStart = "op://";
    private const string Page = "https://dragoant.github.io/Configuration/1password/";

    /// <summary>The account to read from; null by default, and needed only when you have several.</summary>
    /// <remarks>
    /// Null or an empty text leaves the choice to <c>op</c>:
    /// <see href="https://dragoant.github.io/Configuration/1password/#the-first-value"/>
    /// </remarks>
    /// <example><code>o.AddExtension&lt;OnePasswordExtension&gt;(op => op.Account = "contoso.1password.com");</code></example>
    public string? Account { get; set; }

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected internal override void AddBuiltInFunctions() => AddFunc(Names.OnePass, Read);

    private string Read(ExpressionContext context, string reference)
    {
        if (!reference.StartsWith(ReferenceStart, StringComparison.Ordinal))
        {
            throw context.Fail(
                $"the reference does not start with {ReferenceStart}.",
                $"use Copy Secret Reference in the menu of the field in 1Password, see {Page}.");
        }

        string[] account = string.IsNullOrWhiteSpace(Account) ? [] : ["--account", Account];
        return Run(context, ["read", "--no-newline", reference, .. account]) ?? throw context.Fail(
            "1Password did not give the value.",
            $"""run op read "<reference>"{(account.Length == 0 ? "" : " --account <account>")} in a terminal: """
            + "it prints the reason, or the value when it works.");
    }

    private static string? Run(ExpressionContext context, string[] arguments)
    {
        try
        {
            return context.RunCommand(Command, arguments);
        }
        catch (ExpressionException error) when (Errors.IsCommandNotFound(error))
        {
            throw context.Fail(
                $"the command '{Command}' is not found.",
                $"install the command-line tool of 1Password, then restart the terminal and the IDE, see {Page}.");
        }
    }

    /// <summary>The names of the functions of this extension, for a fallback or a test.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/1password/#the-first-value"/></remarks>
    /// <example><code>op.AddFallback(OnePasswordExtension.Names.OnePass, (ctx, reference) => "dev");</code></example>
    public static class Names
    {
        /// <summary>The field that a secret reference names: <c>~{1pass(op://vault/item/field)}</c>.</summary>
        /// <remarks>
        /// A missing item and a locked 1Password are errors and not "no value", so <c>??</c> hides them only with <c>FallbackOnFailure</c>:
        /// <see href="https://dragoant.github.io/Configuration/1password/#errors"/>.
        /// A password with <c>;</c> or <c>"</c> needs <c>| conn</c> in a connection string:
        /// <see href="https://dragoant.github.io/Configuration/formats/#the-formats"/>.
        /// </remarks>
        /// <example><code>"Db": "Server=db;Password=~{1pass(op://dev/retail/password) | conn}"</code></example>
        public const string OnePass = "1pass";
    }
}
