namespace DragoAnt.Configuration.Expressions.Tests;

internal static class RealCommand
{
    /// <summary>The first start of a command on a cold machine can take longer than the 30 s of the library.</summary>
    public static TimeSpan Timeout { get; } = TimeSpan.FromMinutes(3);
}
