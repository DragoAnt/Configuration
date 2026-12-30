using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Azure.Core.Pipeline;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed record VaultRequest(string Host, string Path, string? Token);

/// <summary>Answers like Key Vault without a network, for the errors that a container cannot give.</summary>
internal sealed class FakeVault(Func<string, CancellationToken, Task<(int Status, string Body)>> answer) : HttpMessageHandler
{
    private const string Error = """{"error":{"code":"hunter2","message":"hunter2"}}""";
    private const string NotFound = """{"error":{"code":"SecretNotFound","message":"hunter2"}}""";

    private readonly ConcurrentQueue<VaultRequest> _requests = new();

    /// <summary>A new name for each vault: the SDK remembers the login address of a host until the process ends.</summary>
    public string Name { get; } = $"contoso-{Guid.NewGuid():N}"[..24];

    public string Resource { get; init; } = "https://vault.azure.net";

    public bool NeedsLogin { get; init; } = true;

    public FakeLogin Login { get; init; } = new();

    public IReadOnlyList<VaultRequest> Requests => [.. _requests];

    public IReadOnlyList<VaultRequest> RequestsWithToken => [.. _requests.Where(request => request.Token is not null)];

    public static FakeVault Has(string value) => Answers(200, SecretWith(value));

    public static FakeVault Answers(int status, string body = Error) => new((_, _) => Task.FromResult((status, body)));

    public static FakeVault HasNoSecret(int statusOfDeleted = 404, string bodyOfDeleted = NotFound) => new((path, _) =>
        Task.FromResult(path.StartsWith("/deletedsecrets/", StringComparison.Ordinal)
            ? (statusOfDeleted, bodyOfDeleted)
            : (404, NotFound)));

    public static string SecretWith(string value) =>
        JsonSerializer.Serialize(new { value, id = "https://contoso.vault.azure.net/secrets/db/1" });

    public void Use(AzureExtension azure) => (azure.Credential, azure.Transport) = (Login, new HttpClientTransport(this));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        var token = request.Headers.Authorization?.Parameter;
        _requests.Enqueue(new(uri.Host, uri.AbsolutePath, token));
        if (token is null && NeedsLogin)
        {
            var challenge = new HttpResponseMessage(HttpStatusCode.Unauthorized) { RequestMessage = request };
            challenge.Headers.TryAddWithoutValidation(
                "WWW-Authenticate",
                $"Bearer authorization=\"https://login.contoso.example/{Guid.Empty}\", resource=\"{Resource}\"");
            return challenge;
        }

        var (status, body) = await answer(uri.AbsolutePath, cancellationToken);
        return new((HttpStatusCode)status)
        {
            RequestMessage = request,
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
    }
}
