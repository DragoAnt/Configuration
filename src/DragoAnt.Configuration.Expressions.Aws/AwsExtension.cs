namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads values from AWS Secrets Manager and Parameter Store with the login of the AWS CLI.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/aws/"/></remarks>
/// <example><code>o.AddExtension&lt;AwsExtension&gt;(aws => aws.Profile = "contoso-dev");</code></example>
public sealed class AwsExtension : ExpressionExtension<ExpressionContext>
{
    /// <summary>The profile of the AWS CLI; without it the normal search of the AWS SDK counts.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/aws/#settings"/></remarks>
    /// <example><code>o.AddExtension&lt;AwsExtension&gt;(aws => aws.Profile = "contoso-dev");</code></example>
    public string? Profile { get; set; }

    /// <summary>The region of the values; without it the region of <see cref="Profile"/> or the normal search of the AWS SDK counts.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/aws/#settings"/></remarks>
    /// <example><code>o.AddExtension&lt;AwsExtension&gt;(aws => aws.Region = "eu-west-1");</code></example>
    public string? Region { get; set; }

    /// <summary>The address of a local test container that is called instead of AWS.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/aws/#test-container"/></remarks>
    /// <example><code>o.AddExtension&lt;AwsExtension&gt;(aws => aws.ServiceUrl = "http://localhost:5000");</code></example>
    public string? ServiceUrl { get; set; }

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected override void AddBuiltInFunctions()
    {
        var store = new AwsStore(this);
        AddFuncAny(Names.Secret, store.ReadSecret).AddFunc(Names.Param, store.ReadParameter);
    }

    /// <summary>The function names of this extension.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/aws/"/></remarks>
    /// <example><code>aws.AddFallbackAny(AwsExtension.Names.Secret, (ctx, arguments) => "abc-50");</code></example>
    public static class Names
    {
        /// <summary><c>~{aws-secret(contoso/db)}</c> is a secret, and <c>~{aws-secret(contoso/db, password)}</c> is one field of a JSON secret.</summary>
        /// <remarks><see href="https://dragoant.github.io/Configuration/aws/#aws-secret"/></remarks>
        /// <example><code>"Password": "~{aws-secret(contoso/db, password)}"</code></example>
        public const string Secret = "aws-secret";

        /// <summary><c>~{aws-param(/contoso/db/password)}</c> is a decrypted parameter.</summary>
        /// <remarks><see href="https://dragoant.github.io/Configuration/aws/#aws-param"/></remarks>
        /// <example><code>"Password": "~{aws-param(/contoso/db/password)}"</code></example>
        public const string Param = "aws-param";
    }
}
