using System.Diagnostics;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class MacKeyringTests : IDisposable
{
    private const string Text = "~{keyring(contoso, Robin Poe)}";

    private readonly ExtensionReader<KeyringExtension> _reader = new();
    private readonly FakeCommand _security;
    private Reply _password = new(0);
    private Reply _details = new(0);

    public MacKeyringTests() =>
        _security = new("security", arguments => arguments[^1] == "-w" ? _password : _details);

    public void Dispose()
    {
        _security.Dispose();
        _reader.Dispose();
    }

    [Theory]
    [InlineData("hunter2")]
    [InlineData("ab;cd")]
    [InlineData("a space at the end ")]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("6869")]
    public void The_output_is_the_value(string password)
    {
        _password = new(0, $"{password}\n");

        _reader.Read(Text, UseFake).Should().Be(password);

        _security.Calls.Should().ContainSingle().Which.Should()
            .Equal("find-generic-password", "-s", "contoso", "-a", "Robin Poe", "-w");
    }

    [Theory]
    [InlineData("c3bc", "0xC3BC  \"\\303\\274\"", "ü")]
    [InlineData("ffffffc3ffffffbc", "0xC3BC  \"\\303\\274\"", "ü")]
    [InlineData("610a", "0x610A  \"a\\012\"", "a\n")]
    [InlineData("c3bc", "\"c3bc\"", "c3bc")]
    public void An_output_that_can_be_hexadecimal_is_checked(string output, string details, string password)
    {
        _password = new(0, $"{output}\n");
        _details = new(0, "keychain: \"login\"\n", $"password: {details}\n");

        _reader.Read(Text, UseFake).Should().Be(password);

        _security.Calls.Should().HaveCount(2);
        _security.Calls[1].Should().Equal("find-generic-password", "-s", "contoso", "-a", "Robin Poe", "-g");
    }

    [Fact]
    public void A_password_that_is_not_utf8_is_an_error()
    {
        _password = new(0, "e974e9\n");
        _details = new(0, "", "password: 0xE974E9  \"\\351t\\351\"\n");

        _reader.Fail("~{keyring(contoso, Robin Poe) ?? dev}", UseFake).Should()
            .Contain("the entry is not text in UTF-8").And.NotContain("e974e9").And.NotContain("\uFFFD");
    }

    [Fact]
    public void One_argument_asks_for_the_name_without_a_user()
    {
        _password = new(0, "c3bc\n");
        _details = new(0, "keychain: \"login\"\n", "password: 0xC3BC  \"\\303\\274\"\n");

        _reader.Read("~{keyring(contoso)}", UseFake).Should().Be("ü");

        _security.Calls.Should().HaveCount(2);
        _security.Calls[0].Should().Equal("find-generic-password", "-s", "contoso", "-w");
        _security.Calls[1].Should().Equal("find-generic-password", "-s", "contoso", "-g");
    }

    [Fact]
    public void Exit_code_44_is_no_value()
    {
        _password = new(44, "", "The specified item could not be found in the keychain.");

        _reader.Fail(Text, UseFake).Should().Contain("has no value.");
        _reader.Read("~{keyring(contoso, Robin Poe) ?? dev}", UseFake).Should().Be("dev");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(36)]
    [InlineData(51)]
    [InlineData(128)]
    public void Every_other_exit_code_is_an_error(int exitCode)
    {
        _password = new(exitCode, "hunter2", "hunter2");

        _reader.Fail("~{keyring(contoso, Robin Poe) ?? dev}", UseFake).Should()
            .Contain($"the keychain did not give the entry (exit code {exitCode}).").And.Contain("security unlock-keychain");
    }

    [Fact]
    public void A_failure_of_the_check_is_an_error()
    {
        _password = new(0, "c3bc\n");
        _details = new(51, "hunter2", "hunter2");

        _reader.Fail(Text, UseFake).Should().Contain("exit code 51");
    }

    [Theory]
    [InlineData("hunter2")]
    [InlineData("ab;cd")]
    [InlineData("ü")]
    [InlineData("a space at the end ")]
    [InlineData("c3bc")]
    [InlineData("back\\slash \"quote\"")]
    [InlineData("a line break at the end\n")]
    public void A_real_entry_is_read(string password)
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Needs the macOS Keychain.");
        var service = $"da-config-test-{Guid.NewGuid():N}";
        var text = $"~{{keyring({service}, Robin Poe)}}";
        _reader.Fail(text).Should().Contain("has no value.");
        Security("add-generic-password", "-s", service, "-a", "Robin Poe", "-w", password).Should().Be(0);
        try
        {
            _reader.Read(text).Should().Be(password);
            _reader.Read($"~{{keyring({service})}}").Should().Be(password);
            _reader.Read($"~{{keyring({service}, other) ?? dev}}").Should().Be("dev");
        }
        finally
        {
            Security("delete-generic-password", "-s", service, "-a", "Robin Poe").Should().Be(0);
        }
    }

    private void UseFake(KeyringExtension keyring) =>
        keyring.Store = (context, service, user) => MacKeyring.Read(context, _security.File, service, user);

    private static int Security(params string[] arguments)
    {
        var start = new ProcessStartInfo(MacKeyring.Command)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;
        process.WaitForExit();
        return process.ExitCode;
    }
}
