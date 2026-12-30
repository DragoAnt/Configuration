using Azure.Core.Pipeline;
using Azure.Security.KeyVault.Secrets;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Key Vault in a container; it starts when a test asks for it, so a machine without Docker can skip the tests.</summary>
public sealed class LowkeyVault : IAsyncDisposable
{
    private const string Image = "nagyesta/lowkey-vault:8.0.0";
    private const ushort Port = 8443;

    private readonly Lazy<Task<IContainer>> _container = new(Start);

    public async Task<string> GetUrl() => $"https://localhost:{(await _container.Value).GetMappedPublicPort(Port)}";

    public async ValueTask DisposeAsync()
    {
        if (_container.IsValueCreated)
            await (await _container.Value).DisposeAsync();
    }

    internal static SecretClient CreateClient(string url) => new(new(url), new FakeLogin(), new()
    {
        Transport = CreateTransport(),
        DisableChallengeResourceVerification = true,
    });

    internal static HttpClientTransport CreateTransport() => new(AcceptOwnCertificate());

    private static HttpClientHandler AcceptOwnCertificate() => new()
    {
        ServerCertificateCustomValidationCallback = (request, _, _, _) => request.RequestUri is { Host: "localhost" or "127.0.0.1" },
    };

    private static async Task<IContainer> Start()
    {
        var container = new ContainerBuilder(Image)
            .WithEnvironment(
                "LOWKEY_ARGS",
                $"--server.port={Port} --LOWKEY_VAULT_RELAXED_PORTS=true --LOWKEY_VAULT_NAMES=dev")
            .WithPortBinding(Port, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request
                .UsingTls()
                .UsingHttpMessageHandler(AcceptOwnCertificate())
                .ForPort(Port)
                .ForPath("/ping")))
            .Build();
        await container.StartAsync();
        return container;
    }
}
