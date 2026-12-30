namespace DragoAnt.Configuration.Expressions.Evaluation;

/// <summary>Cancels its token after a time, on its own thread: a timer waits for a free thread of the pool.</summary>
internal sealed class Deadline : IDisposable
{
    private readonly CancellationTokenSource _source = new();
    private readonly ManualResetEventSlim _end = new();

    public Deadline(TimeSpan limit)
    {
        Token = _source.Token;
        new Thread(() => Watch(limit)) { IsBackground = true, Name = "Expression timeout" }.UnsafeStart();
    }

    public CancellationToken Token { get; }

    public void Dispose() => _end.Set();

    private void Watch(TimeSpan limit)
    {
        if (!_end.Wait(limit))
        {
            Cancel();
            // The function can still use the wait handle of the token.
            _end.Wait();
        }

        _source.Dispose();
    }

    private void Cancel()
    {
        try
        {
            _source.Cancel();
        }
        catch (AggregateException)
        {
            // A callback of the function failed; on this thread its error would end the process.
        }
    }
}
