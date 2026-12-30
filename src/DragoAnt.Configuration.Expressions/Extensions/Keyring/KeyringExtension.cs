namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads secrets from the keyring of the system: Windows Credential Manager, macOS Keychain or the Linux Secret Service.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/keyring/"/></remarks>
/// <example><code>o.AddExtension&lt;KeyringExtension&gt;();</code></example>
public sealed class KeyringExtension : ExpressionExtension<ExpressionContext>
{
    internal const string Page = "https://dragoant.github.io/Configuration/keyring/";

    internal Func<ExpressionContext, string, string, string?> Store { get; set; } = ReadFromSystem;

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected internal override void AddBuiltInFunctions() => AddFunc(Names.Keyring, Read);

    private string? Read(ExpressionContext context, string service, string user)
    {
        // An empty name makes some of the tools return any entry.
        if (service.Length == 0 || user.Length == 0)
        {
            throw context.Fail(
                "the service or the user is empty.",
                $"write both, like ~{{keyring(contoso, Robin Poe)}}, see {Page}.");
        }

        return Store(context, service, user);
    }

    private static string? ReadFromSystem(ExpressionContext context, string service, string user)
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

    /// <summary>The names of the functions of this extension.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/keyring/"/></remarks>
    /// <example><code>keyring.AddFallback(KeyringExtension.Names.Keyring, (ctx, service, user) => "dev");</code></example>
    public static class Names
    {
        /// <summary>The password of a user for a service: <c>~{keyring(service, user)}</c>.</summary>
        /// <remarks>
        /// <see href="https://dragoant.github.io/Configuration/keyring/"/>.
        /// A password with <c>;</c> or <c>"</c> needs <c>| conn</c> in a connection string:
        /// <see href="https://dragoant.github.io/Configuration/formats/"/>.
        /// </remarks>
        /// <example><code>"Db": "Server=db;Password=~{keyring(contoso, Robin Poe) | conn}"</code></example>
        public const string Keyring = "keyring";
    }
}
