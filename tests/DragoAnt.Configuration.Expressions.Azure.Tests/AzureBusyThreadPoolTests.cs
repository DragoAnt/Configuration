using System.Diagnostics;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Tests that block the thread pool of the test process run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class BusyThreadPoolGroup
{
    public const string Name = "thread pool";
}

[Collection(BusyThreadPoolGroup.Name)]
public sealed class AzureBusyThreadPoolTests
{
    [Fact]
    public void A_vault_that_does_not_answer_ends_at_the_timeout()
    {
        using var vault = new FakeVault(async (_, stop) =>
        {
            await Task.Delay(Timeout.Infinite, stop);
            return default;
        });
        using var pool = new BusyThreadPool();
        var time = Stopwatch.StartNew();

        AzureReader.Fail($"azure-secret({vault.Name}, db)", azure =>
        {
            vault.Use(azure);
            azure.FunctionTimeout = TimeSpan.FromSeconds(1);
        }).Should().Contain("took longer than 1 s");

        time.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "the pool is busy for longer");
    }
}
