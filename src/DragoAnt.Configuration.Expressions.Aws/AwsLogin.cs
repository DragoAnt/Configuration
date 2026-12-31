using Amazon;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.Runtime.Credentials;
using Amazon.SecretsManager;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Finds a login with SSO, and tells a missing login from one that is refused or expired.</summary>
internal sealed class AwsLogin(AwsExtension settings)
{
    // The search of the SDK refuses a profile with SSO, from the settings and from the environment.
    public AWSCredentials? FindSso() =>
        FindSsoProfile() is { } profile && new CredentialProfileStoreChain().TryGetAWSCredentials(profile.Name, out var login)
            ? login
            : null;

    /// <summary>Says if a call failed because this machine has no login; it can look for one again, so it takes time.</summary>
    /// <remarks>The SDK gives the same type for a missing region and for an expired login with SSO, so the type alone is not enough.</remarks>
    public bool IsMissing(Exception error)
    {
        if (!CanBeMissing(error))
            return false;
        if (FindSsoProfile() is { } profile)
            return LacksSsoToken(profile);

        var config = new AmazonSecretsManagerConfig();
        if (!string.IsNullOrEmpty(settings.Profile))
            config.Profile = new Profile(settings.Profile);
        try
        {
            DefaultAWSCredentialsIdentityResolver.GetCredentials(config);
            return false;
        }
        catch (Exception again)
        {
            return CanBeMissing(again);
        }
    }

    // The check uses an internal type that a newer SDK can move: without an answer the login is not called missing.
    private bool LacksSsoToken(CredentialProfile profile)
    {
        try
        {
            return !settings.HasSsoToken(profile.Options);
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Other types below AmazonClientException name another reason, such as an assembly that is not there.
    private static bool CanBeMissing(Exception error) =>
        error is ProfileNotFoundException || error.GetType() == typeof(AmazonClientException);

    private CredentialProfile? FindSsoProfile()
    {
        var name = settings.Profile;
        if (string.IsNullOrEmpty(name))
        {
            if (IsSet("AWS_ACCESS_KEY_ID") || IsSet("AWS_WEB_IDENTITY_TOKEN_FILE"))
                return null;
            name = IsSet("AWS_PROFILE") ? Environment.GetEnvironmentVariable("AWS_PROFILE") : "default";
        }

        return new CredentialProfileStoreChain().TryGetProfile(name, out var profile) && !string.IsNullOrEmpty(profile.Options.SsoAccountId)
            ? profile
            : null;
    }

    private static bool IsSet(string variable) => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(variable));
}
