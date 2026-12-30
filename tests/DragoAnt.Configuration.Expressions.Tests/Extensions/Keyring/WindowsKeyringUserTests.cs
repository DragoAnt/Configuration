using System.Text;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class WindowsKeyringUserTests : IDisposable
{
    private const string OnlyWindows = "Needs the Windows Credential Manager.";
    private const string StoreCommand = "run cmdkey /generic:NAME /user:LOGIN /pass in a terminal";

    private readonly string _service = $"da-config-test-{Guid.NewGuid():N}";
    private readonly ExtensionReader<KeyringExtension> _reader = new();

    private string TextWithFallback => $"~{{keyring-user({_service}) ?? dev}}";

    public void Dispose() => _reader.Dispose();

    [Theory]
    [InlineData("Robin Poe")]
    [InlineData("CONTOSO\\app")]
    [InlineData("ü")]
    public void One_entry_gives_the_login_and_the_password(string login)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, login, Encoding.Unicode.GetBytes("hunter2"));

        _reader.Read($"User Id=~{{keyring-user({_service}) | conn}}; Password=~{{keyring({_service}) | conn}}").Should()
            .Be($"User Id={(login.Contains(' ') ? $"\"{login}\"" : login)}; Password=hunter2");
    }

    [Fact]
    public void A_missing_entry_has_no_value_and_its_error_has_the_command_that_stores_it()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);

        _reader.Read(TextWithFallback).Should().Be("dev");
        _reader.Fail($"~{{keyring-user({_service})}}").Should()
            .Contain("has no value: the entry of the keyring does not exist.").And.Contain(StoreCommand).And
            .Contain("https://dragoant.github.io/Configuration/errors/#no-value");
    }

    [Fact]
    public void An_entry_without_a_login_is_an_error()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, "", Encoding.Unicode.GetBytes("hunter2"));

        _reader.Fail(TextWithFallback).Should()
            .Contain("the entry of the keyring has no login.").And.Contain(StoreCommand).And.EndWith("#no-login");
    }
}
