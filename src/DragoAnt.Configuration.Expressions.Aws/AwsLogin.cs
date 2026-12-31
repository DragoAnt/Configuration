using Amazon;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.Runtime.Credentials;
using Amazon.Runtime.Credentials.Internal;
using Amazon.SecretsManager;
using Amazon.Util;
using Amazon.Util.Internal;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Finds a login with SSO, and tells a missing login from one that is refused or expired.</summary>
internal sealed class AwsLogin(AwsExtension settings)
{
    // The search of the SDK refuses a profile with SSO, from the settings and from the environment.
    public AWSCredentials? FindSso() =>
        FindProfile() is { } profile && UsesSso(profile) && new CredentialProfileStoreChain().TryGetAWSCredentials(profile.Name, out var login)
            ? login
            : null;

    /// <summary>Says if a call failed because this machine has no login; it can look for one again, so it takes time.</summary>
    /// <remarks>The SDK gives the same type for a missing region and for an expired login with SSO, so the type alone is not enough.</remarks>
    public bool IsMissing(Exception error)
    {
        if (!CanBeMissing(error))
            return false;
        if (FindProfile() is { } profile && (UsesSso(profile) || UsesSignin(profile)))
            return LacksSession(profile);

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

    // The check uses internal types that a newer SDK can move: without an answer the login is not called missing.
    private bool LacksSession(CredentialProfile profile)
    {
        try
        {
            return UsesSso(profile) ? !settings.HasSsoToken(profile.Options) : !HasSigninToken(profile.Options.LoginSession);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool HasSigninToken(string session) =>
        new LoginTokenFileCache(CryptoUtilFactory.CryptoInstance, new FileRetriever(), new DirectoryRetriever())
            .TryGetLoginToken(session, null, out _);

    private static bool UsesSso(CredentialProfile profile) => !string.IsNullOrEmpty(profile.Options.SsoAccountId);

    private static bool UsesSignin(CredentialProfile profile) => !string.IsNullOrEmpty(profile.Options.LoginSession);

    // Other types below AmazonClientException name another reason, such as an assembly that is not there.
    private static bool CanBeMissing(Exception error) =>
        error is ProfileNotFoundException || error.GetType() == typeof(AmazonClientException);

    private CredentialProfile? FindProfile()
    {
        var name = settings.Profile;
        if (string.IsNullOrEmpty(name))
        {
            if (IsSet("AWS_ACCESS_KEY_ID") || IsSet("AWS_WEB_IDENTITY_TOKEN_FILE"))
                return null;
            name = IsSet("AWS_PROFILE") ? Environment.GetEnvironmentVariable("AWS_PROFILE") : "default";
        }

        return new CredentialProfileStoreChain().TryGetProfile(name, out var profile) ? profile : null;
    }

    private static bool IsSet(string variable) => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(variable));
}
