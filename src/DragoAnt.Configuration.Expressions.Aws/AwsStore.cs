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
        var text = secret.SecretString
            ?? throw ctx.Fail("the secret is binary.", "store it as a text; a binary secret cannot be a configuration value.");
        return arguments.Count == 1 ? text : ReadField(ctx, text, arguments[1]);
    }

    public string? ReadParameter(ExpressionContext ctx, string name)
    {
        var request = new GetParameterRequest { Name = name, WithDecryption = true };
        return Call(ctx, () => Parameters().GetParameterAsync(request, ctx.CancellationToken)).Parameter.Value;
    }

    private static string? ReadField(ExpressionContext ctx, string secret, string field)
    {
        try
        {
            using var json = JsonDocument.Parse(secret);
            if (json.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (!json.RootElement.TryGetProperty(field, out var value))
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
            return call().GetAwaiter().GetResult();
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
        var profile = string.IsNullOrEmpty(settings.Profile) ? "" : $" --profile {settings.Profile}";
        return $"run 'aws sso login{profile}', or set Profile and Region of AwsExtension to the account that has the value.";
    }

    private AmazonSecretsManagerClient Secrets()
    {
        lock (_gate)
            return _secrets ??= new(Configure(new AmazonSecretsManagerConfig()));
    }

    private AmazonSimpleSystemsManagementClient Parameters()
    {
        lock (_gate)
            return _parameters ??= new(Configure(new AmazonSimpleSystemsManagementConfig()));
    }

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
