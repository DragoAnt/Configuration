namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads secrets from the keyring of the system: Windows Credential Manager, macOS Keychain or the Linux Secret Service.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/keyring/#the-first-value"/></remarks>
/// <example><code>o.AddExtension&lt;KeyringExtension&gt;();</code></example>
public sealed class KeyringExtension : ExpressionExtension<ExpressionContext>
{
    internal const string Page = "https://dragoant.github.io/Configuration/keyring/";

    /// <summary>Reads an entry by its service and user; without a user the service is the name of the entry.</summary>
    internal Func<ExpressionContext, string, string?, string?> Store { get; set; } = ReadFromSystem;

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected internal override void AddBuiltInFunctions() => AddFuncAny(Names.Keyring, Read);

    private string? Read(ExpressionContext context, IReadOnlyList<string> arguments)
    {
        if (arguments.Count is not (1 or 2))
        {
            throw context.Fail(
                $"it has {arguments.Count} arguments.",
                "write ~{keyring(name)} or ~{keyring(service, user)}.");
        }

        // An empty name makes some of the tools return any entry.
        if (arguments.Any(argument => argument.Length == 0))
        {
            throw arguments.Count == 1
                ? context.Fail("the name is empty.", $"write it, like ~{{keyring(contoso)}}, see {Page}.")
                : context.Fail(
                    "the service or the user is empty.",
                    $"write both, like ~{{keyring(contoso, Robin Poe)}}, see {Page}.");
        }

        return Store(context, arguments[0], arguments.ElementAtOrDefault(1));
    }

    private static string? ReadFromSystem(ExpressionContext context, string service, string? user)
    {
        if (OperatingSystem.IsWindows())
            return WindowsKeyring.Read(context, service, user);
        if (OperatingSystem.IsMacOS())
            return MacKeyring.Read(context, MacKeyring.Command, service, user);
        if (OperatingSystem.IsLinux())
            return LinuxKeyring.Read(context, LinuxKeyring.Command, service, user);

        throw context.Fail(
            "this system has no keyring that can be read.",
            $"use another function here, see {Page}.");
    }

    /// <summary>The names of the functions of this extension, for a fallback or a test.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/keyring/#the-first-value"/></remarks>
    /// <example><code>keyring.AddFallbackAny(KeyringExtension.Names.Keyring, (ctx, arguments) => "dev");</code></example>
    public static class Names
    {
        /// <summary><c>~{keyring(name)}</c> is the password of an entry, and <c>~{keyring(service, user)}</c> is the one of a user for a service.</summary>
        /// <remarks>
        /// An entry that does not exist has no value; a locked keyring is an error:
        /// <see href="https://dragoant.github.io/Configuration/keyring/#two-arguments"/>.
        /// A password with <c>;</c> or <c>"</c> needs <c>| conn</c> in a connection string:
        /// <see href="https://dragoant.github.io/Configuration/formats/#the-formats"/>.
        /// </remarks>
        /// <example><code>"Db": "Server=db;Password=~{keyring(contoso) | conn}"</code></example>
        public const string Keyring = "keyring";
    }
}
