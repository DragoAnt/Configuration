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

    [Theory]
    [InlineData("Robin Poe")]
    [InlineData("other")]
    [InlineData("")]
    public void One_argument_finds_the_entry_by_its_name_whatever_its_user_is(string user)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, user, Encoding.Unicode.GetBytes("hunter2"));

        _reader.Read($"~{{keyring({_service})}}").Should().Be("hunter2");
    }

    [Fact]
    public void One_argument_does_not_look_for_a_name_with_a_user()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential($"{User}@{_service}", User, Encoding.Unicode.GetBytes("right"));

        _reader.Fail($"~{{keyring({_service})}}").Should().Contain("has no value.");
        _reader.Read($"~{{keyring({User}@{_service})}}").Should().Be("right");
    }

    [Fact]
    public void A_missing_entry_is_no_value()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);

        _reader.Fail(Text).Should().Contain("has no value.");
        _reader.Read($"~{{keyring({_service}, {User}) ?? dev}}").Should().Be("dev");
        _reader.Read($"~{{keyring({_service}) ?? dev}}").Should().Be("dev");
    }

    [Theory]
    [InlineData("ab;cd")]
    [InlineData("ü")]
    [InlineData("пароль")]
    [InlineData("密码")]
    [InlineData("8 signs.")]
    [InlineData("9 signs..")]
    [InlineData("secret\n")]
    [InlineData("secret\r\n")]
    [InlineData("a\ttab")]
    public void An_entry_is_read_as_utf8_and_as_utf16(string password)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var utf8 = new WindowsCredential(_service, User, Encoding.UTF8.GetBytes(password));
        using var utf16 = new WindowsCredential($"{_service}-16", User, Encoding.Unicode.GetBytes(password));

        _reader.Read(Text).Should().Be(password);
        _reader.Read($"~{{keyring({_service}-16, {User})}}").Should().Be(password);
    }

    [Theory]
    [InlineData("hunter")]
    [InlineData("contoso1")]
    [InlineData("пароль")]
    public void An_entry_in_utf8_with_one_final_zero_byte_is_read_without_it(string password)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, User, [.. Encoding.UTF8.GetBytes(password), 0]);

        _reader.Read(Text).Should().Be(password);
    }

    [Fact]
    public void Utf16_text_with_its_final_zero_is_read_without_it()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, User, Encoding.Unicode.GetBytes("ab\0"));

        _reader.Read(Text).Should().Be("ab");
    }

    [Theory]
    [InlineData("你好1")]
    [InlineData("1你好")]
    [InlineData("a")]
    public void Utf16_text_with_an_ascii_character_is_read_right(string password)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, User, Encoding.Unicode.GetBytes(password));

        _reader.Read(Text).Should().Be(password);
    }

    [Theory]
    [InlineData("你好", "`O}Y")]
    public void Known_limit_utf16_text_that_is_also_valid_utf8_is_read_wrongly(string password, string expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, User, Encoding.Unicode.GetBytes(password));

        _reader.Read(Text).Should().Be(expected);
    }

    [Fact]
    public void An_ascii_character_at_the_start_makes_utf16_clear()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, User, Encoding.Unicode.GetBytes("1你好"));

        _reader.Read(Text).Should().Be("1你好");
    }

    [Theory]
    [InlineData(0xFF)]
    [InlineData(0x00)]
    [InlineData(0x07)]
    public void An_odd_length_that_is_not_utf8_text_is_an_error(byte wrong)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        using var entry = new WindowsCredential(_service, User, [.. "hunter2"u8, wrong, wrong]);

        _reader.Fail($"~{{keyring({_service}, {User}) ?? dev}}").Should().Contain("the entry has no text that can be read.");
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
