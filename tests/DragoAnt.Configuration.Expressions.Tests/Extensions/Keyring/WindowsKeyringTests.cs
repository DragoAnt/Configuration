using System.Text;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class WindowsKeyringTests : IDisposable
{
    private const string OnlyWindows = "Needs the Windows Credential Manager.";
    private const string User = "Robin Poe";

    private readonly string _service = $"da-config-test-{Guid.NewGuid():N}";
    private readonly ExtensionReader<KeyringExtension> _reader = new();

    private string Text => $"~{{keyring({_service}, {User})}}";

    public void Dispose() => _reader.Dispose();

    [Theory]
    [InlineData("hunter2")]
    [InlineData("ab;cd")]
    [InlineData("ü")]
    [InlineData("a space at the end ")]
    [InlineData("a line break at the end\n")]
    [InlineData("")]
    public void An_entry_is_read(string password)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, User, Encoding.Unicode.GetBytes(password));

        _reader.Read(Text).Should().Be(password);
    }

    [Fact]
    public void An_entry_of_a_second_user_is_found_under_both_names()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var other = new WindowsCredential(_service, "other", Encoding.Unicode.GetBytes("wrong"));
        using var entry = new WindowsCredential($"{User}@{_service}", User, Encoding.Unicode.GetBytes("right"));

        _reader.Read(Text).Should().Be("right");
        _reader.Read($"~{{keyring({_service}, other)}}").Should().Be("wrong");
    }

    [Fact]
    public void An_entry_of_another_user_is_no_value()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var other = new WindowsCredential(_service, "other", Encoding.Unicode.GetBytes("hunter2"));

        _reader.Fail(Text).Should().Contain("has no value.");
    }

    [Fact]
    public void A_missing_entry_is_no_value()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);

        _reader.Fail(Text).Should().Contain("has no value.");
        _reader.Read($"~{{keyring({_service}, {User}) ?? dev}}").Should().Be("dev");
    }

    [Fact]
    public void An_entry_with_an_odd_length_is_read_as_utf8()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, User, "ab;ü"u8.ToArray());

        _reader.Read(Text).Should().Be("ab;ü");
    }

    [Fact]
    public void An_error_of_windows_is_not_no_value()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        var tooLong = "hunter2" + new string('x', 40_000);

        _reader.Fail($"~{{keyring('{tooLong}', {User}) ?? dev}}").Should()
            .MatchRegex(@"Windows did not give the entry \(error \d+\)\.").And.Contain("control /name Microsoft.CredentialManager");
    }
}
