using System.Text.Json;
using Amazon;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;
using SecretNotFoundException = Amazon.SecretsManager.Model.ResourceNotFoundException;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Calls AWS and turns its errors into texts without a value.</summary>
internal sealed class AwsStore(AwsExtension settings)
{
    private const int LongestCode = 64;

    private readonly object _gate = new();
    private AmazonSecretsManagerClient? _secrets;
    private AmazonSimpleSystemsManagementClient? _parameters;

    public string? ReadSecret(ExpressionContext ctx, IReadOnlyList<string> arguments)
    {
        if (arguments.Count is not (1 or 2))
            throw ctx.Fail($"it has {arguments.Count} arguments.", "write ~{aws-secret(name)} or ~{aws-secret(name, field)}.");

        var request = new GetSecretValueRequest { SecretId = arguments[0] };
        var secret = Call(ctx, () => Secrets().GetSecretValueAsync(request, ctx.CancellationToken));
        if (secret is { SecretString: null, SecretBinary: not null })
            throw ctx.Fail("the secret is binary.", "store it as a text; a binary secret cannot be a configuration value.");

        var text = secret.SecretString ?? throw WithoutValue(ctx);
        return arguments.Count == 1 ? text : ReadField(ctx, text, arguments[1]);
    }

    public string? ReadParameter(ExpressionContext ctx, string name)
    {
        var request = new GetParameterRequest { Name = name, WithDecryption = true };
        var answer = Call(ctx, () => Parameters().GetParameterAsync(request, ctx.CancellationToken));
        return answer.Parameter?.Value ?? throw WithoutValue(ctx);
    }

    private static Exception WithoutValue(ExpressionContext ctx) => ctx.Fail(
        "AWS answered without a value.",
        "check the value in AWS, and the address when ServiceUrl or AWS_ENDPOINT_URL is set.");

    private static string? ReadField(ExpressionContext ctx, string secret, string field)
    {
        try
        {
            using var json = JsonDocument.Parse(secret);
            if (json.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (!json.RootElement.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null)
                    return null;
                return value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
            }
        }
        catch (JsonException)
        {
        }

        throw ctx.Fail(
            "the secret is not a JSON object, so it has no fields.",
            "write ~{aws-secret(name)} for the whole secret, or store it as a JSON object.");
    }

    private T Call<T>(ExpressionContext ctx, Func<Task<T>> call)
    {
        try
        {
            // The SDK looks for the login without the token, so the wait ends here and not in the SDK.
            return Task.Run(call, ctx.CancellationToken).WaitAsync(ctx.CancellationToken).GetAwaiter().GetResult();
        }
        // By type, not by code: the login with SSO has a ResourceNotFoundException too, for a wrong role.
        catch (Exception error) when (error is SecretNotFoundException or ParameterNotFoundException)
        {
            throw ctx.NoValue();
        }
        catch (Exception error) when (!ctx.CancellationToken.IsCancellationRequested)
        {
            throw ctx.Fail($"the call of AWS failed with {CodeOf(error)}.", LoginFix());
        }
    }

    // The code comes from the server, so only a text that looks like a name is shown.
    private static string CodeOf(Exception error) =>
        error is AmazonServiceException { ErrorCode: { Length: > 0 and <= LongestCode } code } && code.All(char.IsAsciiLetter)
            ? code
            : error.GetType().Name;

    private string LoginFix()
    {
        var profile = settings.Profile switch
        {
            null or "" => "",
            var name when name.Contains(' ') => $" --profile \"{name}\"",
            var name => $" --profile {name}",
        };
        return $"run 'aws sso login{profile}', or set Profile and Region of AwsExtension to the account that has the value.";
    }

    private AmazonSecretsManagerClient Secrets()
    {
        lock (_gate)
        {
            if (_secrets is not null)
                return _secrets;

            var config = Configure(new AmazonSecretsManagerConfig());
            return _secrets = FindSsoLogin() is { } login ? new(login, config) : new(config);
        }
    }

    private AmazonSimpleSystemsManagementClient Parameters()
    {
        lock (_gate)
        {
            if (_parameters is not null)
                return _parameters;

            var config = Configure(new AmazonSimpleSystemsManagementConfig());
            return _parameters = FindSsoLogin() is { } login ? new(login, config) : new(config);
        }
    }

    // The search of the SDK refuses a profile with SSO, from the settings and from the environment.
    private AWSCredentials? FindSsoLogin()
    {
        var name = settings.Profile;
        if (string.IsNullOrEmpty(name))
        {
            if (IsSet("AWS_ACCESS_KEY_ID") || IsSet("AWS_WEB_IDENTITY_TOKEN_FILE"))
                return null;
            name = IsSet("AWS_PROFILE") ? Environment.GetEnvironmentVariable("AWS_PROFILE") : "default";
        }

        var profiles = new CredentialProfileStoreChain();
        return profiles.TryGetProfile(name, out var profile)
            && !string.IsNullOrEmpty(profile.Options.SsoAccountId)
            && profiles.TryGetAWSCredentials(name, out var login)
                ? login
                : null;
    }

    private static bool IsSet(string variable) => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(variable));

    private T Configure<T>(T config)
        where T : ClientConfig
    {
        config.MaxErrorRetry = 1;
        if (!string.IsNullOrEmpty(settings.Profile))
            config.Profile = new Profile(settings.Profile);

        if (FindRegion() is { } region)
        {
            config.RegionEndpoint = region;
            // An address, here or in AWS_ENDPOINT_URL, hides the region: without this line the SDK signs for us-east-1.
            config.AuthenticationRegion = region.SystemName;
        }

        if (!string.IsNullOrEmpty(settings.ServiceUrl))
            config.ServiceURL = settings.ServiceUrl;
        return config;
    }

    private RegionEndpoint? FindRegion()
    {
        if (!string.IsNullOrEmpty(settings.Region))
            return RegionEndpoint.GetBySystemName(settings.Region);

        // The SDK takes only the login from the profile of a client, not its region.
        return !string.IsNullOrEmpty(settings.Profile)
            && new CredentialProfileStoreChain().TryGetProfile(settings.Profile, out var profile)
                ? profile.Region
                : null;
    }
}
