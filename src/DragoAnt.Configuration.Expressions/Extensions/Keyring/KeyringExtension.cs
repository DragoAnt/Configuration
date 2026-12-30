namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads secrets from the keyring of the system: Windows Credential Manager, macOS Keychain or the Linux Secret Service.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/keyring/#the-first-value"/></remarks>
/// <example><code>o.AddExtension&lt;KeyringExtension&gt;();</code></example>
public sealed class KeyringExtension : ExpressionExtension<ExpressionContext>
{
    internal const string Page = "https://dragoant.github.io/Configuration/keyring/";

    internal const string StoreHint = "NAME is the name in the expression, and the command asks for the password.";

    /// <summary>Reads an entry by its service and user; without a user the service is the name of the entry.</summary>
    internal Func<ExpressionContext, string, string?, string?> Store { get; set; } = ReadFromSystem;

    /// <summary>Reads the login of an entry by its service.</summary>
    internal Func<ExpressionContext, string, string> UserStore { get; set; } = ReadUserFromSystem;

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected internal override void AddBuiltIns() =>
        AddFuncAny(Names.Keyring, Read).AddFunc(Names.KeyringUser, ReadUser);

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

    private string ReadUser(ExpressionContext context, string service) => service.Length > 0
        ? UserStore(context, service)
        : throw context.Fail("the name is empty.", $"write it, like ~{{keyring-user(contoso)}}, see {Page}.");

    private static string? ReadFromSystem(ExpressionContext context, string service, string? user)
    {
        if (OperatingSystem.IsWindows())
            return WindowsKeyring.Read(context, service, user);
        if (OperatingSystem.IsMacOS())
            return MacKeyring.Read(context, MacKeyring.Command, service, user);
        if (OperatingSystem.IsLinux())
            return LinuxKeyring.Read(context, LinuxKeyring.Command, service, user);

        throw NoKeyring(context);
    }

    private static string ReadUserFromSystem(ExpressionContext context, string service)
    {
        if (OperatingSystem.IsWindows())
            return WindowsKeyring.ReadUser(context, service);
        if (OperatingSystem.IsMacOS())
            return MacKeyring.ReadUser(context, MacKeyring.Command, service);
        if (OperatingSystem.IsLinux())
            return LinuxKeyring.ReadUser(context, LinuxKeyring.Command, service);

        throw NoKeyring(context);
    }

    internal static Exception NoKeyring(ExpressionContext context) => context.Unavailable(
        "this system has no keyring that can be read.",
        $"use another function here, see {Page}.");

    /// <summary>Ends keyring-user without a value; the error, when there is no fallback, says how to store the entry.</summary>
    internal static Exception NoEntry(string fix) => new NoValueException((place, _) => Errors.NoKeyringEntry(place, fix));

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

        /// <summary><c>~{keyring-user(name)}</c> is the login of the same entry.</summary>
        /// <remarks>
        /// An entry that does not exist has no value. An entry without a login is an error, and <c>??</c> hides it only with
        /// <c>FallbackOnFailure</c>: <see href="https://dragoant.github.io/Configuration/keyring/#the-login"/>
        /// </remarks>
        /// <example><code>"Db": "User Id=~{keyring-user(my-db) | conn}; Password=~{keyring(my-db) | conn}"</code></example>
        public const string KeyringUser = "keyring-user";
    }
}
