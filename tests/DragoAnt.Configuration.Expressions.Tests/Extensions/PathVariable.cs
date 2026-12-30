namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Tests that change PATH of the test process run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PathVariableTests
{
    public const string Name = "PATH";
}

/// <summary>Changes PATH of this process only, until it is disposed.</summary>
internal sealed class PathVariable : IDisposable
{
    private const string Variable = "PATH";

    private readonly string? _before = Environment.GetEnvironmentVariable(Variable);

    public void PutFirst(string folder) => Set($"{folder}{Path.PathSeparator}{_before}");

    public void Set(string? value) => Environment.SetEnvironmentVariable(Variable, value);

    public void Dispose() => Set(_before);
}
