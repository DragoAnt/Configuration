using Amazon.Runtime.CredentialManagement;
using Amazon.Runtime.Credentials.Internal;
using Amazon.Util;
using Amazon.Util.Internal;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads values from AWS Secrets Manager and Parameter Store with the login of the AWS CLI.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/aws/#the-first-value"/></remarks>
/// <example><code>o.AddExtension&lt;AwsExtension&gt;(aws => aws.Profile = "contoso-dev");</code></example>
public sealed class AwsExtension : ExpressionExtension<ExpressionContext>
{
    /// <summary>The profile of the AWS CLI; null by default, so the normal search of the AWS SDK counts.</summary>
    /// <remarks>
    /// An empty text is the same as null. Leave it out in a container or in CI:
    /// <see href="https://dragoant.github.io/Configuration/aws/#settings"/>
    /// </remarks>
    /// <example><code>o.AddExtension&lt;AwsExtension&gt;(aws => aws.Profile = "contoso-dev");</code></example>
    public string? Profile { get; set; }

    /// <summary>The region of the values; null by default, so the region of <see cref="Profile"/> or the normal search of the AWS SDK counts.</summary>
    /// <remarks>
    /// An empty text is the same as null:
    /// <see href="https://dragoant.github.io/Configuration/aws/#settings"/>
    /// </remarks>
    /// <example><code>o.AddExtension&lt;AwsExtension&gt;(aws => aws.Region = "eu-west-1");</code></example>
    public string? Region { get; set; }

    /// <summary>The address of a local test container that is called instead of AWS; null by default.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/aws/#test-container"/></remarks>
    /// <example><code>o.AddExtension&lt;AwsExtension&gt;(aws => aws.ServiceUrl = "http://localhost:5001");</code></example>
    public string? ServiceUrl { get; set; }

    /// <summary>Says if the AWS CLI has kept a login with SSO, also an expired one; a test replaces it.</summary>
    internal Func<CredentialProfileOptions, bool> HasSsoToken { get; set; } = profile =>
        new SSOTokenFileCache(CryptoUtilFactory.CryptoInstance, new FileRetriever(), new DirectoryRetriever()).Exists(profile);

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected override void AddBuiltIns()
    {
        var store = new AwsStore(this);
        AddFuncAny(Names.Secret, store.ReadSecret).AddFunc(Names.Param, store.ReadParameter);
    }

    /// <summary>The names of the functions of this extension, for a fallback or a test.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/aws/#the-first-value"/></remarks>
    /// <example><code>aws.AddFallbackAny(AwsExtension.Names.Secret, (ctx, arguments) => "abc-50");</code></example>
    public static class Names
    {
        /// <summary><c>~{aws-secret(contoso/db)}</c> is a secret, and <c>~{aws-secret(contoso/db, password)}</c> is one field of a JSON secret.</summary>
        /// <remarks>
        /// A secret or a field that does not exist, and a field that is null, have no value:
        /// <see href="https://dragoant.github.io/Configuration/aws/#aws-secret"/>
        /// </remarks>
        /// <example><code>"Password": "~{aws-secret(contoso/db, password)}"</code></example>
        public const string Secret = "aws-secret";

        /// <summary><c>~{aws-param(/contoso/db/password)}</c> is a decrypted parameter.</summary>
        /// <remarks><see href="https://dragoant.github.io/Configuration/aws/#aws-param"/></remarks>
        /// <example><code>"Password": "~{aws-param(/contoso/db/password)}"</code></example>
        public const string Param = "aws-param";
    }
}
