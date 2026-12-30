using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The provider of .NET with fixed values, so that a parallel test does not see them.</summary>
internal sealed class FakeEnvironment(params (string Key, string Value)[] values)
    : EnvironmentVariablesConfigurationProvider, IConfigurationSource
{
    public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

    public override void Load()
    {
        foreach (var (key, value) in values)
            Data[key] = value;
    }
}
