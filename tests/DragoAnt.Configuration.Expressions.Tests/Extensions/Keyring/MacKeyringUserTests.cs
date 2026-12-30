using System.Diagnostics;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class MacKeyringUserTests : IDisposable
{
    private const string Text = "~{keyring-user(contoso)}";
    private const string TextWithFallback = "~{keyring-user(contoso) ?? dev}";

    private readonly ExtensionReader<KeyringExtension> _reader = new();
    private readonly FakeCommand _security;
    private Reply _entry = new(0);

    public MacKeyringUserTests() => _security = new("security", _ => _entry);

    public void Dispose()
    {
        _security.Dispose();
        _reader.Dispose();
    }

    [Theory]
    [InlineData("\"app\"", "app")]
    [InlineData("\"Robin Poe \"", "Robin Poe ")]
    [InlineData("\"a \"quote\"\"", "a \"quote\"")]
    [InlineData("\"c3bc\"", "c3bc")]
    [InlineData("\"0xC3BC\"", "0xC3BC")]
    [InlineData("0xC3BC  \"\\303\\274\"", "ü")]
    [InlineData("0xC3BC", "ü")]
    [InlineData("0x434F4E544F534F5C617070  \"CONTOSO\\134app\"", "CONTOSO\\app")]
    public void The_login_is_the_account_and_the_password_is_not_asked_for(string account, string login)
    {
        _entry = EntryWith(account);

        _reader.Read(Text, UseFake).Should().Be(login);

        _security.Calls.Should().ContainSingle().Which.Should().Equal("find-generic-password", "-s", "contoso");
    }

    [Theory]
    [InlineData("<NULL>")]
    [InlineData("\"\"")]
    [InlineData("")]
    public void An_entry_without_a_login_is_an_error_that_removes_it_first(string account)
    {
        _entry = EntryWith(account);

        _reader.Fail(TextWithFallback, UseFake).Should()
            .Contain("the entry of the keyring has no login.").And
            .Contain("run security delete-generic-password -s NAME, then security add-generic-password -s NAME -a LOGIN -w").And
            .Contain("https://dragoant.github.io/Configuration/errors/#no-login");
    }

    [Fact]
    public void A_missing_entry_has_no_value_and_its_error_has_the_command_that_stores_it()
    {
        _entry = new(44, "", "The specified item could not be found in the keychain.");

        _reader.Read(TextWithFallback, UseFake).Should().Be("dev");
        _reader.Fail(Text, UseFake).Should()
            .Contain("has no value: the entry of the keyring does not exist.").And
            .Contain("run security add-generic-password -s NAME -a LOGIN -w in a terminal").And.EndWith("#no-value");
    }

    [Fact]
    public void A_login_that_is_not_utf8_is_an_error()
    {
        _entry = EntryWith("0xE974E9  \"\\351t\\351\"");

        _reader.Fail(TextWithFallback, UseFake).Should()
            .Contain("the entry is not text in UTF-8").And.NotContain("E974E9").And.NotContain("\uFFFD");
    }

    [Theory]
    [InlineData(36)]
    [InlineData(51)]
    public void Every_other_exit_code_is_an_error(int exitCode)
    {
        _entry = new(exitCode, "hunter2", "hunter2");

        _reader.Fail(TextWithFallback, UseFake).Should()
            .Contain($"the keychain did not give the entry (exit code {exitCode}).");
    }

    [Theory]
    [InlineData("app")]
    [InlineData("ü")]
    [InlineData("CONTOSO\\app")]
    [InlineData("a \"quote\"")]
    public void A_real_login_is_read(string login)
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Needs the macOS Keychain.");
        var service = $"da-config-test-{Guid.NewGuid():N}";
        var text = $"~{{keyring-user({service})}}";
        _reader.Fail(text).Should().Contain("does not exist.");
        _reader.Read($"~{{keyring-user({service}) ?? dev}}").Should().Be("dev");
        Security("add-generic-password", "-s", service, "-a", login, "-w", "hunter2").Should().Be(0);
        try
        {
            _reader.Read(text).Should().Be(login);
        }
        finally
        {
            Security("delete-generic-password", "-s", service, "-a", login).Should().Be(0);
        }
    }

    // The label is before the account and may look like one.
    private static Reply EntryWith(string account) => new(
        0,
        $"""
        keychain: "/Users/robin/Library/Keychains/login.keychain-db"
        version: 512
        class: "genp"
        attributes:
            0x00000007 <blob>="a label with "acct"<blob>="wrong""
            0x00000008 <blob>=<NULL>
            "acct"<blob>={account}
            "gena"<blob>=<NULL>
            "svce"<blob>="contoso"

        """.ReplaceLineEndings("\n"));

    private void UseFake(KeyringExtension keyring) =>
        keyring.UserStore = (context, service) => MacKeyring.ReadUser(context, _security.File, service);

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
