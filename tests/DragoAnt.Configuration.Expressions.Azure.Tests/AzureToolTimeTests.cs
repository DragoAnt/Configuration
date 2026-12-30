using System.Reflection;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The time of the function decides how long a login tool may take, not the time limit of the SDK.</summary>
public sealed class AzureToolTimeTests : IDisposable
{
    private const string Token = """{"accessToken":"contoso-token","expiresOn":"2099-01-01 00:00:00.000000","expires_on":4070908800}""";

    private readonly TempFolder _temp = new();
    private readonly string? _path = Environment.GetEnvironmentVariable("PATH");

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PATH", _path);
        _temp.Dispose();
    }

    // The limit of the SDK for this tool is 13 seconds.
    [Fact]
    public void A_slow_login_tool_has_the_time_of_the_function()
    {
        AddSlowTool(seconds: 15);
        using var vault = FakeVault.Has("hunter2");

        AzureReader.Read($"~{{azure-secret({vault.Name}, db)}}", azure =>
        {
            vault.Use(azure);
            azure.Credential = null;
            azure.FunctionTimeout = TimeSpan.FromMinutes(1);
        }).Should().Be("hunter2");

        vault.RequestsWithToken.Should().ContainSingle().Which.Token.Should().Be("contoso-token");
    }

    [Fact]
    public void No_default_login_has_a_shorter_limit_than_a_function_can_have()
    {
        foreach (var login in new AzureExtension().CreateLogins())
        {
            var limits = login.GetType()
                .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(property => property.PropertyType == typeof(TimeSpan))
                .Select(property => (TimeSpan)property.GetValue(login)!)
                .Concat(login.GetType()
                    .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(field => field.FieldType == typeof(TimeSpan))
                    .Select(field => (TimeSpan)field.GetValue(login)!));

            limits.Should().NotBeEmpty(login.GetType().Name).And.OnlyContain(limit => limit >= TimeSpan.FromDays(24), login.GetType().Name);
        }
    }

    private void AddSlowTool(int seconds)
    {
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(Path.Combine(_temp.Path, "az.cmd"), $"@ping -n {seconds + 1} 127.0.0.1 >nul\r\n@echo {Token}\r\n");
        }
        else
        {
            var file = Path.Combine(_temp.Path, "az");
            File.WriteAllText(file, $"#!/bin/sh\nsleep {seconds}\necho '{Token}'\n");
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Environment.SetEnvironmentVariable("PATH", _temp.Path + Path.PathSeparator + _path);
    }
}
