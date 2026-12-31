using System.Runtime.CompilerServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Hides the AWS login of this machine from the tests; only variables of the test process change.</summary>
internal static class AwsEnvironment
{
    private static readonly TempFolder Temp = new();

    public static string ConfigFile { get; } = Path.Combine(Temp.Path, "config");

    public static string CredentialsFile { get; } = Path.Combine(Temp.Path, "credentials");

    /// <summary>Where <c>aws login</c> keeps its sessions; the SDK keeps this path too.</summary>
    public static string SessionFolder { get; } = Directory.CreateDirectory(Path.Combine(Temp.Path, "sessions")).FullName;

    [ModuleInitializer]
    internal static void UseOnlyTestLogins()
    {
        var names = Environment.GetEnvironmentVariables().Keys.Cast<string>()
            .Where(name => name.StartsWith("AWS_", StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var name in names)
            Environment.SetEnvironmentVariable(name, null);

        HttpClient.DefaultProxy = ClosedProxy.Instance;

        AppDomain.CurrentDomain.ProcessExit += (_, _) => Temp.Dispose();
        var folder = Path.Combine(AppContext.BaseDirectory, "aws");
        File.Copy(Path.Combine(folder, "credentials"), CredentialsFile);
        File.Copy(Path.Combine(folder, "config"), ConfigFile);

        Environment.SetEnvironmentVariable("AWS_SHARED_CREDENTIALS_FILE", CredentialsFile);
        Environment.SetEnvironmentVariable("AWS_CONFIG_FILE", ConfigFile);
        Environment.SetEnvironmentVariable("AWS_LOGIN_CACHE_DIRECTORY", SessionFolder);
        Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", "test");
        Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", "test");
        Environment.SetEnvironmentVariable("AWS_EC2_METADATA_DISABLED", "true");
    }
}
