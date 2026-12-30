using System.Runtime.CompilerServices;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

internal class RecordingService : IHostedService
{
    public List<string> Calls { get; } = [];

    public Task StartAsync(CancellationToken cancellationToken) => Record();

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    protected Task Record([CallerMemberName] string name = "")
    {
        Calls.Add(name);
        return Task.CompletedTask;
    }
}

internal sealed class RecordingLifecycleService : RecordingService, IHostedLifecycleService
{
    public Task StartingAsync(CancellationToken cancellationToken) => Record();

    public Task StartedAsync(CancellationToken cancellationToken) => Record();

    public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
