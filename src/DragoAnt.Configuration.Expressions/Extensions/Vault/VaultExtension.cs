namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads secrets from the key-value engine, version 2, of a Vault or OpenBao server.</summary>
/// <remarks>
/// The token comes from the variable <c>VAULT_TOKEN</c> or from <c>vault login</c>:
/// <see href="https://dragoant.github.io/Configuration/vault/#log-in"/>
/// </remarks>
/// <example><code>o.AddExtension&lt;VaultExtension&gt;(vault => vault.Address = "https://vault.contoso.com:8200");</code></example>
public sealed class VaultExtension : ExpressionExtension<ExpressionContext>
{
    /// <summary>The http or https address of the server; null by default, so the variable <c>VAULT_ADDR</c> counts.</summary>
    /// <remarks>
    /// When both are missing, a read is an error:
    /// <see href="https://dragoant.github.io/Configuration/vault/#the-first-value"/>
    /// </remarks>
    /// <example><code>o.AddExtension&lt;VaultExtension&gt;(vault => vault.Address = "https://vault.contoso.com:8200");</code></example>
    public string? Address { get; set; }

    /// <summary>The path where the key-value engine is mounted, without <c>/</c> at the start or the end; <c>secret</c> by default.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/vault/#the-first-value"/></remarks>
    /// <example><code>o.AddExtension&lt;VaultExtension&gt;(vault => vault.Mount = "team");</code></example>
    public string Mount { get; set; } = "secret";

    /// <summary>The namespace of the secrets, for a server that has namespaces; null by default, so none is sent.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/vault/#the-first-value"/></remarks>
    /// <example><code>o.AddExtension&lt;VaultExtension&gt;(vault => vault.Namespace = "contoso");</code></example>
    public string? Namespace { get; set; }

    internal Func<string, string?> ReadVariable { get; set; } = Environment.GetEnvironmentVariable;

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected internal override void AddBuiltInFunctions() => AddFunc(Names.Vault, Read);

    private string? Read(ExpressionContext context, string path, string field)
    {
        using var request = new VaultRequestBuilder(context, ReadVariable).Build(Address, Mount, Namespace, path);
        return VaultClient.Read(context, request, field);
    }

    /// <summary>The names of the functions of this extension, for a fallback or a test.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/vault/#the-first-value"/></remarks>
    /// <example><code>vault.AddFallback(VaultExtension.Names.Vault, (ctx, path, field) => "abc-50");</code></example>
    public static class Names
    {
        /// <summary>One field of the newest version of a secret, written as <c>~{vault(path, field)}</c>.</summary>
        /// <remarks>
        /// A secret or a field that does not exist, and a field that is null, have no value. Every other problem is an error:
        /// <see href="https://dragoant.github.io/Configuration/vault/#the-first-value"/>
        /// </remarks>
        /// <example><code>"Main": "Server=db;Password=~{vault(app/db, password) | conn}"</code></example>
        public const string Vault = "vault";
    }
}
