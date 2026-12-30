using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>AWS in a container; it starts when a test asks for it, so a machine without Docker can skip the tests.</summary>
public sealed class MotoServer : IAsyncDisposable
{
    private const string Image = "motoserver/moto:5.2.6";
    private const ushort Port = 5000;

    private readonly Lazy<Task<IContainer>> _container = new(Start);

    public async Task<string> GetUrl()
    {
        var container = await _container.Value;
        return $"http://{container.Hostname}:{container.GetMappedPublicPort(Port)}";
    }

    public async ValueTask DisposeAsync()
    {
        if (_container.IsValueCreated)
            await (await _container.Value).DisposeAsync();
    }

    private static async Task<IContainer> Start()
    {
        var container = new ContainerBuilder(Image)
            .WithPortBinding(Port, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilHttpRequestIsSucceeded(request => request.ForPort(Port).ForPath("/moto-api/")))
            .Build();
        await container.StartAsync();
        return container;
    }
}
