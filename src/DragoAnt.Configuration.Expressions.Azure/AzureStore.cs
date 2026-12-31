using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Calls Key Vault and turns its errors into texts without a value.</summary>
internal sealed class AzureStore(AzureExtension settings)
{
    private const int LongestSecretName = 127;
    private const int NotFound = 404;
    private const int Forbidden = 403;
    private const int TooManyRequests = 429;
    private const string AddressFix = "check the address of the vault.";
    private const string LoginFix =
        "run 'az login' with an account that can read the secret, or set Credential of AzureExtension.";

    private readonly object _gate = new();
    private readonly Dictionary<Uri, SecretClient> _clients = [];
    private TokenCredential? _login;

    // FunctionTimeout ends a call, and it can be 24 days or without a limit; the short limits of the SDK would end a slow tool as a refused login.
    private static readonly TimeSpan ToolLimit = TimeSpan.FromDays(24);

    public static TokenCredential[] DefaultLogins() =>
    [
        new AzureCliCredential(new AzureCliCredentialOptions { ProcessTimeout = ToolLimit }),
        new AzureDeveloperCliCredential(new AzureDeveloperCliCredentialOptions { ProcessTimeout = ToolLimit }),
        new VisualStudioCredential(new VisualStudioCredentialOptions { ProcessTimeout = ToolLimit }),
        new AzurePowerShellCredential(new AzurePowerShellCredentialOptions { ProcessTimeout = ToolLimit }),
    ];

    public string? ReadSecret(ExpressionContext ctx, string vault, string name)
    {
        var address = FindAddress(vault) ?? throw ctx.Fail(
            "the vault is not a name and not an https address.",
            "write ~{azure-secret(contoso-dev, name)} or ~{azure-secret(https://contoso-dev.vault.azure.net, name)}.");
        if (name.Length is 0 or > LongestSecretName || !HasOnlyNameCharacters(name))
            throw ctx.Fail(
                "Key Vault does not allow this name of a secret.",
                $"use 1 to {LongestSecretName} letters, digits and '-'.");

        var client = ClientOf(address);
        var secret = Call(ctx, () => client.GetSecretAsync(name, cancellationToken: ctx.CancellationToken), IsMissing);
        if (secret is null)
            return IsDeleted(ctx, client, name)
                ? throw ctx.Fail(
                    "the secret is deleted.",
                    "run 'az login', and then 'az keyvault secret recover' with the vault and the name.")
                : null;

        return secret.Value ?? throw ctx.Fail("the vault gave an answer without a value.", AddressFix);
    }

    // A web server that is not a vault answers 404 too, and "??" must not hide a wrong address.
    private static bool IsMissing(RequestFailedException error) => error is { Status: NotFound, ErrorCode: "SecretNotFound" };

    // The vault answers 404 for a deleted secret too; without the right to see deleted ones it counts as missing.
    private static bool IsDeleted(ExpressionContext ctx, SecretClient client, string name) =>
        Call(
            ctx,
            () => client.GetDeletedSecretAsync(name, ctx.CancellationToken),
            error => IsMissing(error) || error.Status == Forbidden) is not null;

    private static T? Call<T>(ExpressionContext ctx, Func<Task<Response<T>>> call, Func<RequestFailedException, bool> isNothing)
        where T : class
    {
        try
        {
            // The SDK needs a free thread of the pool to see the token, so the wait ends here and not in the SDK.
#pragma warning disable VSTHRD002 // A configuration value is read without await.
            return Task.Run(call, ctx.CancellationToken).WaitAsync(ctx.CancellationToken).GetAwaiter().GetResult().Value;
#pragma warning restore VSTHRD002
        }
        catch (RequestFailedException error) when (isNothing(error))
        {
            return null;
        }
        catch (Exception error) when (!ctx.CancellationToken.IsCancellationRequested)
        {
            throw Describe(ctx, error);
        }
    }

    // After a retry the SDK throws all errors in one.
    private static Exception Describe(ExpressionContext ctx, Exception error) => error switch
    {
        AggregateException { InnerExceptions: [.., var last] } => Describe(ctx, last),
        CredentialUnavailableException => ctx.Unavailable("no login was found.", LoginFix),
        AuthenticationFailedException => ctx.Fail("the login was refused.", LoginFix),
        RequestFailedException { Status: 0 } => ctx.Fail(
            "the vault cannot be reached.",
            "check the name of the vault and the network."),
        RequestFailedException { Status: Forbidden } => ctx.Fail(
            $"the vault answered with status {Forbidden}: no access, or the secret is disabled.",
            LoginFix),
        RequestFailedException failed => ctx.Fail($"the vault answered with status {failed.Status}.", FixOf(failed.Status)),
        _ => ctx.Fail(
            $"the call of the vault failed with {error.GetType().Name}.",
            "check the address of the vault, or run 'az login'."),
    };

    private static string FixOf(int status) => status switch
    {
        NotFound => AddressFix,
        TooManyRequests or >= 500 => "try again later, or check the state of the vault.",
        _ => LoginFix,
    };

    private static Uri? FindAddress(string vault)
    {
        var text = HasOnlyNameCharacters(vault) ? $"https://{vault}.vault.azure.net" : vault;
        return Uri.TryCreate(text, UriKind.Absolute, out var address)
            && address.Scheme == Uri.UriSchemeHttps
            && address is { UserInfo: "", PathAndQuery: "/", Fragment: "" }
                ? address
                : null;
    }

    private static bool HasOnlyNameCharacters(string text) =>
        text.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    private SecretClient ClientOf(Uri address)
    {
        lock (_gate)
        {
            if (_clients.TryGetValue(address, out var known))
                return known;

            _login ??= settings.Credential ?? new ChainedTokenCredential(settings.CreateLogins());
            return _clients[address] = new(address, _login, CreateOptions(address));
        }
    }

    private SecretClientOptions CreateOptions(Uri address)
    {
        // A test container names a resource that is not a part of its address.
        var options = new SecretClientOptions { DisableChallengeResourceVerification = address.Host == "localhost" };
        options.Retry.MaxRetries = 1;
        if (settings.Transport is { } transport)
            options.Transport = transport;
        return options;
    }
}
