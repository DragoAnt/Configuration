using Azure.Core;
using Azure.Core.Pipeline;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads secrets from Azure Key Vault with the login of a developer tool.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/azure/"/></remarks>
/// <example><code>o.AddExtension&lt;AzureExtension&gt;();</code></example>
public sealed class AzureExtension : ExpressionExtension<ExpressionContext>
{
    /// <summary>The login for the vaults; without it the Azure CLI, the Azure Developer CLI, Visual Studio and Azure PowerShell are asked in this order.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/azure/#settings"/></remarks>
    /// <example><code>o.AddExtension&lt;AzureExtension&gt;(azure => azure.Credential = new AzureCliCredential());</code></example>
    public TokenCredential? Credential { get; set; }

    internal Func<TokenCredential[]> CreateLogins { get; set; } = AzureStore.DefaultLogins;

    internal HttpPipelineTransport? Transport { get; set; }

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected override void AddBuiltInFunctions() => AddFunc(Names.Secret, new AzureStore(this).ReadSecret);

    /// <summary>The function names of this extension.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/azure/"/></remarks>
    /// <example><code>azure.AddFallback(AzureExtension.Names.Secret, (ctx, vault, name) => "abc-50");</code></example>
    public static class Names
    {
        /// <summary><c>~{azure-secret(contoso-dev, db-password)}</c> is the newest version of a secret in a vault.</summary>
        /// <remarks><see href="https://dragoant.github.io/Configuration/azure/#azure-secret"/></remarks>
        /// <example><code>"Password": "~{azure-secret(contoso-dev, db-password)}"</code></example>
        public const string Secret = "azure-secret";
    }
}
