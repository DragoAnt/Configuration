using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The provider of .NET with fixed values, so that a parallel test does not see them.</summary>
internal sealed class FakeEnvironment(params (string Key, string Value)[] values)
    : EnvironmentVariablesConfigurationProvider, IConfigurationSource
{
    /// <summary>What ToString gives; it can be different in another version of .NET.</summary>
    public string? Text { get; init; }

    public override string ToString() => Text ?? base.ToString()!;

    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    public override void Load()
    {
        foreach (var (key, value) in values)
            Data[key] = value;
    }
}
