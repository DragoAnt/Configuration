using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Tests that block the thread pool of the test process run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class BusyThreadPoolGroup
{
    public const string Name = "thread pool";
}

[Collection(BusyThreadPoolGroup.Name)]
public sealed class BusyThreadPoolTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);

    // Enough for a slow machine, and less than the time that the pool stays busy.
    private static readonly TimeSpan NearTheLimit = TimeSpan.FromSeconds(10);

    private readonly TempFolder _temp = new();
    private readonly EvaluatorHost _host = new();

    public BusyThreadPoolTests() => _host.Options.FunctionTimeout = Limit;

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_function_that_waits_for_its_token_ends_at_the_timeout()
    {
        _host.Options.AddFunc("slow", ctx =>
        {
            ctx.CancellationToken.WaitHandle.WaitOne();
            throw new OperationCanceledException();
        });

        EndsNearTheLimit("~{slow}");
    }

    [Fact]
    public void A_command_that_hangs_ends_at_the_timeout()
    {
        var file = Path.Combine(_temp.Path, "id.txt");
        _host.Options.AddFunc("slow", ctx => ctx.RunCommand(Probe.File, "sleep", file));

        EndsNearTheLimit("~{slow}");
    }

    [Fact]
    public void A_vault_that_does_not_answer_ends_at_the_timeout()
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        _host.Options.AddExtension<VaultExtension>(vault =>
        {
            vault.Address = $"http://127.0.0.1:{((IPEndPoint)server.LocalEndpoint).Port}";
            vault.ReadVariable = name => name == "VAULT_TOKEN" ? "test" : null;
        });

        try
        {
            EndsNearTheLimit("~{vault(app/db, password)}");
        }
        finally
        {
            server.Stop();
        }
    }

    [Fact]
    public void A_command_that_ends_gives_its_output()
    {
        _host.Options.FunctionTimeout = NearTheLimit;
        _host.Options.AddFunc("print", ctx => ctx.RunCommand(Probe.File, "print", "abc-50"));

        using var pool = new BusyThreadPool();

        _host.Evaluate("~{print}").Should().Be("abc-50");
    }

    private void EndsNearTheLimit(string text)
    {
        using var pool = new BusyThreadPool();
        var time = Stopwatch.StartNew();

        _host.Fail(text).Message.Should().Contain("took longer than 1 s");

        time.Elapsed.Should().BeLessThan(NearTheLimit);
    }
}
