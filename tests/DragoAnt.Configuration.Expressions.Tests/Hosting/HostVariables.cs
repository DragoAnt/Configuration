namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Sets the variables that name an environment and the current folder, for this process only; tests that use it run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class HostVariables : IDisposable
{
    public const string Name = "DOTNET_ENVIRONMENT";

    private static readonly string[] Names = ["DOTNET_ENVIRONMENT", "ASPNETCORE_ENVIRONMENT", "ENVIRONMENT"];

    private readonly string?[] _before = [.. Names.Select(Environment.GetEnvironmentVariable)];
    private readonly string _folder = Directory.GetCurrentDirectory();

    public HostVariables() => Set(null, null);

    // The host does not read ENVIRONMENT, but it is in the configuration of the application.
    public void Set(string? dotnet, string? aspNetCore, string? plain = null) => SetAll([dotnet, aspNetCore, plain]);

    public void Dispose()
    {
        SetAll(_before);
        Directory.SetCurrentDirectory(_folder);
    }

    private static void SetAll(string?[] values)
    {
        for (var index = 0; index < Names.Length; index++)
            Environment.SetEnvironmentVariable(Names[index], values[index]);
    }
}
