namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Blocks every thread of the pool until it is disposed, and lets the pool add no thread.</summary>
internal sealed class BusyThreadPool : IDisposable
{
    private const int Blockers = 1000;

    // A test that waits for the pool must fail and not run for ever.
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(20);

    private readonly ManualResetEventSlim _release = new();
    private readonly CountdownEvent _running = new(Blockers + 1);
    private readonly (int Workers, int Ports) _least;
    private readonly (int Workers, int Ports) _most;

    public BusyThreadPool()
    {
        ThreadPool.GetMinThreads(out _least.Workers, out _least.Ports);
        ThreadPool.GetMaxThreads(out _most.Workers, out _most.Ports);
        var threads = Environment.ProcessorCount;
        ThreadPool.SetMinThreads(threads, _least.Ports).Should().BeTrue();
        ThreadPool.SetMaxThreads(threads, _most.Ports).Should().BeTrue();

        new Thread(ReleaseAtTheEnd) { IsBackground = true }.Start();
        var started = 0;
        for (var i = 0; i < Blockers; i++)
        {
            ThreadPool.UnsafeQueueUserWorkItem(
                _ =>
                {
                    Interlocked.Increment(ref started);
                    _release.Wait();
                    _running.Signal();
                },
                null);
        }

        // One thread can be the one of the test itself.
        SpinWait.SpinUntil(() => Volatile.Read(ref started) >= threads - 1, Longest).Should().BeTrue();
    }

    public void Dispose()
    {
        _release.Set();
        ThreadPool.SetMaxThreads(_most.Workers, _most.Ports);
        ThreadPool.SetMinThreads(_least.Workers, _least.Ports);
        _running.Wait();
        _running.Dispose();
        _release.Dispose();
    }

    private void ReleaseAtTheEnd()
    {
        if (!_release.Wait(Longest))
            _release.Set();
        _running.Signal();
    }
}
