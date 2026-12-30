using System.Runtime.CompilerServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Hides the AWS login of this machine from the tests; only variables of the test process change.</summary>
internal static class AwsEnvironment
{
    public const string SlowProfile = "contoso-slow";

    private static readonly TempFolder Temp = new();

    /// <summary>The login of <see cref="SlowProfile"/> writes its process id here and then waits for a minute.</summary>
    public static string SlowProcessIdFile { get; } = Path.Combine(Temp.Path, "slow.pid");

    public static string ConfigFile { get; } = Path.Combine(Temp.Path, "config");

    public static string CredentialsFile { get; } = Path.Combine(Temp.Path, "credentials");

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
        File.WriteAllText(
            ConfigFile,
            $"""
            {File.ReadAllText(Path.Combine(folder, "config"))}
            [profile {SlowProfile}]
            region = eu-west-1
            credential_process = {Probe.Name} sleep "{SlowProcessIdFile}"
            """);
        // By name, so a space in the path of the program needs no quotes.
        Environment.SetEnvironmentVariable("PATH", $"{Probe.Folder}{Path.PathSeparator}{Environment.GetEnvironmentVariable("PATH")}");

        Environment.SetEnvironmentVariable("AWS_SHARED_CREDENTIALS_FILE", CredentialsFile);
        Environment.SetEnvironmentVariable("AWS_CONFIG_FILE", ConfigFile);
        Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", "test");
        Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", "test");
        Environment.SetEnvironmentVariable("AWS_EC2_METADATA_DISABLED", "true");
    }
}
