using System.Collections;
using System.Runtime.CompilerServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Hides the AWS login of this machine from the tests; only variables of the test process change.</summary>
internal static class AwsEnvironment
{
    [ModuleInitializer]
    internal static void UseOnlyTestLogins()
    {
        var names = Environment.GetEnvironmentVariables().Keys.Cast<string>()
            .Where(name => name.StartsWith("AWS_", StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var name in names)
            Environment.SetEnvironmentVariable(name, null);

        HttpClient.DefaultProxy = ClosedProxy.Instance;

        var folder =Path.Combine(AppContext.BaseDirectory, "aws");
        Environment.SetEnvironmentVariable("AWS_SHARED_CREDENTIALS_FILE", Path.Combine(folder, "credentials"));
        Environment.SetEnvironmentVariable("AWS_CONFIG_FILE", Path.Combine(folder, "config"));
        Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", "test");
        Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", "test");
        Environment.SetEnvironmentVariable("AWS_EC2_METADATA_DISABLED", "true");
    }
}
