namespace DragoAnt.Configuration.Expressions;

internal static class ThreadCompatibility
{
    /// <summary>Starts the thread without the execution context of the caller.</summary>
    public static void UnsafeStart(this Thread thread)
    {
        if (ExecutionContext.IsFlowSuppressed())
        {
            thread.Start();
            return;
        }

        using (ExecutionContext.SuppressFlow())
            thread.Start();
    }
}
