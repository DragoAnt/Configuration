using System.Text.Json;

namespace DragoAnt.Configuration.Expressions;

internal static class VaultClient
{
    // The token of the context ends a call, so the client needs no time of its own.
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    public static string? Read(ExpressionContext context, HttpRequestMessage request, string field)
    {
        using var response = Send(context, request);
        return (int)response.StatusCode switch
        {
            200 => FindField(context, response.Content, field),
            404 => null,
            403 => throw context.Fail(
                "the Vault server refused the token with the status 403.",
                "log in again with 'vault login', and check that this login may read the path."),
            >= 300 and < 400 and var status => throw context.Fail(
                $"the Vault server answered with a redirect, the status {status}; the token is not sent to another address.",
                "set Address of VaultExtension or the variable VAULT_ADDR to the server that has the secrets."),
            var status => throw context.Fail(
                $"the Vault server answered with the status {status}.",
                "check the server with 'vault status', and the address and the mount in the settings of VaultExtension."),
        };
    }

    private static HttpResponseMessage Send(ExpressionContext context, HttpRequestMessage request)
    {
        try
        {
            return Http.Send(request, context.CancellationToken);
        }
        catch (HttpRequestException) when (!context.CancellationToken.IsCancellationRequested)
        {
            throw context.Fail(
                "the Vault server cannot be reached.",
                "check Address of VaultExtension or the variable VAULT_ADDR, the network and the certificate of the server.");
        }
    }

    private static string? FindField(ExpressionContext context, HttpContent content, string field)
    {
        try
        {
            using var answer = JsonDocument.Parse(content.ReadAsStream());
            if (FindObject(answer.RootElement, "data") is { } version && FindObject(version, "data") is { } fields)
            {
                return !fields.TryGetProperty(field, out var value) ? null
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

    private static JsonElement? FindObject(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object
        && parent.TryGetProperty(name, out var child)
        && child.ValueKind == JsonValueKind.Object
            ? child
            : null;
}
