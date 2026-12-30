namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads secrets from the key-value engine, version 2, of a Vault or OpenBao server.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/vault/"/></remarks>
/// <example><code>o.AddExtension&lt;VaultExtension&gt;(vault => vault.Address = "https://vault.contoso.com:8200");</code></example>
public sealed class VaultExtension : ExpressionExtension<ExpressionContext>
{
    /// <summary>The address of the server; without it the variable <c>VAULT_ADDR</c> counts.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/vault/"/></remarks>
    /// <example><code>o.AddExtension&lt;VaultExtension&gt;(vault => vault.Address = "https://vault.contoso.com:8200");</code></example>
    public string? Address { get; set; }

    /// <summary>The path where the key-value engine is mounted, <c>secret</c> by default.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/vault/"/></remarks>
    /// <example><code>o.AddExtension&lt;VaultExtension&gt;(vault => vault.Mount = "team");</code></example>
    public string Mount { get; set; } = "secret";

    /// <summary>The namespace of the secrets, for a server that has namespaces.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/vault/"/></remarks>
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

    /// <summary>The names of the functions.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/vault/"/></remarks>
    /// <example><code>vault.AddFallback(VaultExtension.Names.Vault, (ctx, path, field) => "abc-50");</code></example>
    public static class Names
    {
        /// <summary>One field of a secret, written as <c>~{vault(path, field)}</c>.</summary>
        /// <remarks><see href="https://dragoant.github.io/Configuration/vault/"/></remarks>
        /// <example><code>"Main": "Server=db;Password=~{vault(app/db, password) | conn}"</code></example>
        public const string Vault = "vault";
    }
}
