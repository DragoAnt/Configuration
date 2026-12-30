using Amazon.Runtime;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Tests that change variables of the process, so no other test runs at the same time.</summary>
[CollectionDefinition(nameof(AwsVariables), DisableParallelization = true)]
public sealed class AwsVariables;

/// <summary>A variable of this process for one test; the SDK keeps the region it found, so it must forget it.</summary>
internal sealed class AwsVariable : IDisposable
{
    private readonly string _name;
    private readonly string? _before;

    public AwsVariable(string name, string? value)
    {
        (_name, _before) = (name, Environment.GetEnvironmentVariable(name));
        Set(value);
    }

    public void Dispose() => Set(_before);

    private void Set(string? value)
    {
        Environment.SetEnvironmentVariable(_name, value);
        FallbackRegionFactory.Reset();
    }
}

/// <summary>More profiles for one test; the SDK keeps the paths of its files, so their text changes and not the variables.</summary>
internal sealed class AwsProfiles : IDisposable
{
    private readonly string _configBefore = File.ReadAllText(AwsEnvironment.ConfigFile);
    private readonly string _credentialsBefore = File.ReadAllText(AwsEnvironment.CredentialsFile);

    public AwsProfiles(string config, string credentials) =>
        Write($"{_configBefore}\n{config}\n", $"{_credentialsBefore}\n{credentials}\n");

    public void Dispose() => Write(_configBefore, _credentialsBefore);

    private static void Write(string config, string credentials)
    {
        File.WriteAllText(AwsEnvironment.ConfigFile, config);
        File.WriteAllText(AwsEnvironment.CredentialsFile, credentials);
        FallbackRegionFactory.Reset();
    }
}
