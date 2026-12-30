using System.Net.Http.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>An OpenBao server in dev mode, which answers like Vault.</summary>
internal sealed class OpenBao : IAsyncDisposable
{
    public const string Image =
        "openbao/openbao:latest@sha256:6e7c059d654591ae0bc342e9d86d7f8e8c63ecc3353d1b7ea9087da302969908";

    public const ushort Port = 8200;

    public const string Token = "contoso-root";

    private readonly IContainer _container = new ContainerBuilder(Image)
        .WithCommand("server", "-dev", $"-dev-root-token-id={Token}", $"-dev-listen-address=0.0.0.0:{Port}")
        .WithPortBinding(Port, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer()
            .UntilHttpRequestIsSucceeded(request => request.ForPort(Port).ForPath("/v1/sys/health")))
        .Build();

    public string Address => $"http://{_container.Hostname}:{_container.GetMappedPublicPort(Port)}";

    public string Name => _container.Name.TrimStart('/');

    public ushort HostPort => _container.GetMappedPublicPort(Port);

    public Task Stop(CancellationToken cancellation) => _container.StopAsync(cancellation);

    public static async Task<OpenBao> Start(CancellationToken cancellation)
    {
        var server = new OpenBao();
        try
        {
            await server._container.StartAsync(cancellation);
            return server;
        }
        catch
        {
            await server.DisposeAsync();
            throw;
        }
    }

    public async Task Send(HttpMethod method, string path, object? body, CancellationToken cancellation)
    {
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(method, $"{Address}/v1/{path}");
        request.Headers.Add("X-Vault-Token", Token);
        request.Content = body is null ? null : JsonContent.Create(body);
        using var response = await client.SendAsync(request, cancellation);
        response.EnsureSuccessStatusCode();
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
