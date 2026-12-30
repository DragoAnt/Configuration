using System.Text.Json;

namespace DragoAnt.Configuration.Expressions;

internal static class VaultClient
{
    // Lazy: on .NET Framework a wrong proxy variable is an error here, and a static field would hide it in a TypeInitializationException.
    private static readonly Lazy<HttpClient> Http = new(CreateClient);

    public static string? Read(ExpressionContext context, HttpRequestMessage request, string field)
    {
        using var response = Send(context, request);
        return (int)response.StatusCode switch
        {
            200 => FindField(context, response.Content, field),
            404 when SaysNoSecret(response.Content) => null,
            404 => throw context.Fail(
                "the Vault server answered with the status 404, but not that the secret is missing.",
                "check Address, Mount and Namespace of VaultExtension, and the variable VAULT_ADDR when Address is not set."),
            403 => throw context.Fail(
                "the Vault server refused the token with the status 403.",
                "correct or remove the variable VAULT_TOKEN if it is set, because VAULT_TOKEN wins over 'vault login'; "
                + "without it log in again with 'vault login'. "
                + "Also check Namespace of VaultExtension, and that this login may read the path."),
            >= 300 and < 400 and var status => throw context.Fail(
                $"the Vault server answered with a redirect, the status {status}; the token is not sent to another address.",
                "set Address of VaultExtension or the variable VAULT_ADDR to the server that has the secrets."),
            var status => throw context.Fail(
                $"the Vault server answered with the status {status}.",
                "check the server with 'vault status', and the address and the mount in the settings of VaultExtension."),
        };
    }

    // The token of the context ends a call, so the client needs no time of its own.
    private static HttpClient CreateClient() => new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private static HttpResponseMessage Send(ExpressionContext context, HttpRequestMessage request)
    {
        var client = Http.Value;
        try
        {
            // An own thread: Send can wait for a free thread of the pool, also after the token is cancelled.
            return Task.Factory
                .StartNew(
                    () => client.Send(request, context.CancellationToken),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default)
                .WaitAsync(context.CancellationToken)
                .GetAwaiter()
                .GetResult();
        }
        catch (HttpRequestException) when (!context.CancellationToken.IsCancellationRequested)
        {
            throw context.Fail(
                "the Vault server cannot be reached.",
                "check Address of VaultExtension or the variable VAULT_ADDR, the network and the certificate of the server.");
        }
    }

    // A missing secret has an empty list of errors, a deleted version has metadata; a wrong mount has an error.
    private static bool SaysNoSecret(HttpContent content)
    {
        try
        {
            using var answer = JsonDocument.Parse(content.ReadAsStream());
            return Find(answer.RootElement, "errors", JsonValueKind.Array)?.GetArrayLength() == 0
                || (Find(answer.RootElement, "data", JsonValueKind.Object) is { } version
                    && Find(version, "metadata", JsonValueKind.Object) is not null);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string? FindField(ExpressionContext context, HttpContent content, string field)
    {
        try
        {
            using var answer = JsonDocument.Parse(content.ReadAsStream());
            if (Find(answer.RootElement, "data", JsonValueKind.Object) is { } version
                && Find(version, "data", JsonValueKind.Object) is { } fields)
            {
                return !fields.TryGetProperty(field, out var value) || value.ValueKind == JsonValueKind.Null ? null
                    : value.ValueKind == JsonValueKind.String ? value.GetString()
                    : value.GetRawText();
            }
        }
        catch (JsonException)
        {
            // Not JSON is the same mistake as JSON without fields.
        }

        throw context.Fail(
            "the answer is not from a key-value engine of version 2.",
            "check Address and Mount of VaultExtension; 'vault secrets list -detailed' shows the version of each mount.");
    }

    private static JsonElement? Find(JsonElement parent, string name, JsonValueKind kind) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(name, out var child)
        && child.ValueKind == kind
            ? child
            : null;
}
