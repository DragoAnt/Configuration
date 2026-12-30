namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class LinuxKeyringUserTests : IDisposable
{
    private const string Text = "~{keyring-user(contoso)}";
    private const string TextWithFallback = "~{keyring-user(contoso) ?? dev}";
    private const string Entry = "[/1]\nlabel = contoso\nsecret = hunter2\n";
    private const string Service = "attribute.service = contoso\n";

    private readonly ExtensionReader<KeyringExtension> _reader = new();
    private readonly FakeCommand _secretTool;
    private Func<string[], Reply> _answer = _ => new(0);

    public LinuxKeyringUserTests() => _secretTool = new("secret-tool", arguments => _answer(arguments));

    public void Dispose()
    {
        _secretTool.Dispose();
        _reader.Dispose();
    }

    [Theory]
    [InlineData("Robin Poe")]
    [InlineData("CONTOSO\\app")]
    [InlineData("a = b")]
    [InlineData("a space at the end ")]
    public void The_login_is_an_attribute_in_the_error_stream(string login)
    {
        _answer = _ => new(0, Entry, $"a warning of a library\nattribute.username = {login}\n{Service}");

        _reader.Read(Text, UseFake).Should().Be(login);

        _secretTool.Calls.Should().ContainSingle().Which.Should().Equal("search", "--all", "--", "service", "contoso");
    }

    [Fact]
    public void The_login_is_also_found_in_the_output()
    {
        _answer = _ => new(0, $"{Entry}{Service}attribute.username = ü\n", "a warning of a library");

        _reader.Read(Text, UseFake).Should().Be("ü");
    }

    [Fact]
    public void A_line_of_the_password_is_not_the_login()
    {
        _answer = _ => new(0, $"{Entry}attribute.username = hunter2\n", $"{Service}attribute.username = Robin Poe\n");

        _reader.Read(Text, UseFake).Should().Be("Robin Poe");
    }

    [Fact]
    public void Two_entries_with_the_same_login_have_one_login()
    {
        _answer = _ => new(0, Entry + Entry, string.Concat(Enumerable.Repeat($"{Service}attribute.username = Robin Poe\n", 2)));

        _reader.Read(Text, UseFake).Should().Be("Robin Poe");
    }

    [Theory]
    [InlineData("attribute.username = hunter2\n")]
    [InlineData("attribute.username = \n")]
    [InlineData("")]
    public void Entries_with_different_logins_are_an_error(string second)
    {
        _answer = _ => new(0, Entry + Entry, $"{Service}attribute.username = Robin Poe\n{Service}{second}");

        _reader.Fail(TextWithFallback, UseFake).Should()
            .Contain("different logins for this service").And.NotContain("Robin Poe").And
            .Contain("https://dragoant.github.io/Configuration/errors/#several-logins");
    }

    [Fact]
    public void A_missing_entry_has_no_value_and_its_error_has_the_command_that_stores_it()
    {
        _reader.Read(TextWithFallback, UseFake).Should().Be("dev");
        _reader.Entries.Should().OnlyContain(entry => entry.Id != 3, "a missing entry is no failure");

        _reader.Fail(Text, UseFake).Should()
            .Contain("has no value: the entry of the keyring does not exist.").And
            .Contain("run secret-tool store --label=NAME service NAME username LOGIN in a terminal").And
            .Contain("https://dragoant.github.io/Configuration/errors/#no-value");
    }

    [Theory]
    [InlineData("")]
    [InlineData("attribute.username = \n")]
    public void An_entry_without_a_login_is_an_error_that_removes_it_first(string login)
    {
        _answer = _ => new(0, Entry, Service + login);

        _reader.Fail(TextWithFallback, UseFake).Should()
            .Contain("the entry of the keyring has no login.").And
            .Contain("run secret-tool clear service NAME, then secret-tool store --label=NAME service NAME username LOGIN");
    }

    [Theory]
    [InlineData(1, "secret-tool: hunter2")]
    [InlineData(2, "")]
    public void A_failure_of_the_search_is_an_error_without_its_output(int exitCode, string error)
    {
        _answer = _ => new(exitCode, Entry, error);

        _reader.Fail(TextWithFallback, UseFake).Should().Contain($"the keyring did not give the entry (exit code {exitCode}).");
    }

    [Fact]
    public void A_missing_secret_tool_is_an_error_with_its_package()
    {
        using var empty = new TempFolder();

        _reader.Fail(TextWithFallback, keyring => keyring.UserStore = (context, service) =>
            LinuxKeyring.ReadUser(context, Path.Combine(empty.Path, "secret-tool"), service)).Should()
            .Contain("the command 'secret-tool' is not found.").And.Contain("libsecret-tools");
    }

    [ContainerFact]
    public async Task A_real_login_is_read_also_when_the_keyring_is_locked()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var container = await KeyringContainer.StartNew(cancellation);
        _answer = arguments => container.SecretTool(arguments, cancellation).GetAwaiter().GetResult();
        await container.Store("contoso", "Robin Poe", "hunter2\nattribute.username = hunter2", cancellation);
        await container.Store("no-user", user: null, "hunter2", cancellation);
        await container.Store("many", "a", "hunter2", cancellation);
        await container.Store("many", "b", "hunter2", cancellation);

        _reader.Read(Text, UseFake).Should().Be("Robin Poe");
        _reader.Fail("~{keyring-user(no-user)}", UseFake).Should().Contain("has no login.");
        _reader.Fail("~{keyring-user(missing)}", UseFake).Should().Contain("does not exist.");
        _reader.Read("~{keyring-user(missing) ?? dev}", UseFake).Should().Be("dev");
        _reader.Fail("~{keyring-user(many)}", UseFake).Should().Contain("different logins for this service");

        await container.Store("no-user", "app", "hunter2", cancellation);
        _reader.Fail("~{keyring-user(no-user)}", UseFake).Should().Contain("different logins", "a new entry does not replace the old one");
        (await container.SecretTool(["clear", "service", "no-user"], cancellation)).ExitCode.Should().Be(0);
        await container.Store("no-user", "app", "hunter2", cancellation);
        _reader.Read("~{keyring-user(no-user)}", UseFake).Should().Be("app");

        await container.Lock(cancellation);

        _reader.Read(Text, UseFake).Should().Be("Robin Poe");
    }

    private void UseFake(KeyringExtension keyring) =>
        keyring.UserStore = (context, service) => LinuxKeyring.ReadUser(context, _secretTool.File, service);
}
