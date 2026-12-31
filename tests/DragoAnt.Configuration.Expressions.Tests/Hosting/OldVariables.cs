using System.Reflection;
using System.Reflection.Emit;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Variables of the package before version 6, whose text does not have the prefix.</summary>
internal sealed class OldVariables(string value) : IConfigurationSource
{
    private const string Package = "Microsoft.Extensions.Configuration.EnvironmentVariables";

    private static readonly Type ProviderType = AssemblyBuilder
        .DefineDynamicAssembly(new AssemblyName(Package) { Version = new(5, 0, 0, 0) }, AssemblyBuilderAccess.Run)
        .DefineDynamicModule(Package)
        .DefineType($"{Package}.EnvironmentVariablesConfigurationProvider", TypeAttributes.Public, typeof(ConfigurationProvider))
        .CreateType()!;

    public IConfigurationProvider Build(IConfigurationBuilder builder)
    {
        var provider = (ConfigurationProvider)Activator.CreateInstance(ProviderType)!;
        provider.Set("environment", value);
        return provider;
    }
}
