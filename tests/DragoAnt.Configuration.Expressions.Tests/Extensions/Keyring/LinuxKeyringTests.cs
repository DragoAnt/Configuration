namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class LinuxKeyringTests : IDisposable
{
    private const string Text = "~{keyring(contoso, Robin Poe)}";
    private const string TextWithFallback = "~{keyring(contoso, Robin Poe) ?? dev}";

    private readonly ExtensionReader<KeyringExtension> _reader = new();
    private readonly FakeCommand _secretTool;
    private Func<string[], Reply> _answer = _ => new(0);

    public LinuxKeyringTests() => _secretTool = new("secret-tool", arguments => _answer(arguments));

    public void Dispose()
    {
        _secretTool.Dispose();
        _reader.Dispose();
    }

    [Theory]
    [InlineData("hunter2")]
    [InlineData("ab;cd")]
    [InlineData("ü")]
    [InlineData("a space at the end ")]
    [InlineData("a line break at the end\n")]
    [InlineData("")]
    public void The_output_is_the_value(string password)
    {
        _answer = _ => new(0, password, "a warning of a library");

        _reader.Read(Text, UseFake).Should().Be(password);

        _secretTool.Calls.Should().ContainSingle().Which.Should()
            .Equal("lookup", "--", "service", "contoso", "username", "Robin Poe");
    }

    [Fact]
    public void One_argument_asks_for_the_name_without_a_user()
    {
        _answer = arguments => arguments[0] == "lookup" ? new(1) : new(0, "[/1]\nlabel = contoso\n");

        _reader.Fail("~{keyring(contoso)}", UseFake).Should().Contain("the keyring is locked.");

        _secretTool.Calls.Should().HaveCount(2);
        _secretTool.Calls[0].Should().Equal("lookup", "--", "service", "contoso");
        _secretTool.Calls[1].Should().Equal("search", "--", "service", "contoso");
    }

    [Fact]
    public void The_command_in_an_error_has_no_user_for_one_argument()
    {
        _answer = _ => new(2);

        _reader.Fail("~{keyring(contoso)}", UseFake).Should()
            .Contain("run secret-tool lookup service <name> in a terminal").And.NotContain("username");
    }

    [Fact]
    public void Exit_code_1_without_an_error_text_is_no_value()
    {
        _answer = arguments => new(arguments[0] == "lookup" ? 1 : 0);

        _reader.Fail(Text, UseFake).Should().Contain("has no value.");
        _reader.Read(TextWithFallback, UseFake).Should().Be("dev");
    }

    [Theory]
    [InlineData(1, "secret-tool: hunter2")]
    [InlineData(2, "")]
    [InlineData(127, "hunter2")]
    public void Every_other_failure_is_an_error(int exitCode, string error)
    {
        _answer = _ => new(exitCode, "hunter2", error);

        _reader.Fail(TextWithFallback, UseFake).Should()
            .Contain($"the keyring did not give the entry (exit code {exitCode}).")
            .And.Contain("secret-tool lookup service <service> username <user>");
    }

    [Fact]
    public void An_entry_that_exists_but_is_not_given_is_locked()
    {
        _answer = arguments => arguments[0] == "lookup" ? new(1) : new(0, "[/1]\nlabel = hunter2\n", "attribute.service = hunter2");

        _reader.Fail(TextWithFallback, UseFake).Should().Contain("the keyring is locked.").And.Contain("Fix: unlock it");

        _secretTool.Calls.Should().HaveCount(2);
        _secretTool.Calls[1].Should().Equal("search", "--", "service", "contoso", "username", "Robin Poe");
    }

    [Fact]
    public void A_failure_of_the_search_is_an_error()
    {
        _answer = arguments => new(1, "", arguments[0] == "lookup" ? "" : "hunter2");

        _reader.Fail(TextWithFallback, UseFake).Should().Contain("the keyring did not give the entry (exit code 1).");
    }

    [Fact]
    public void A_missing_secret_tool_is_an_error_with_its_package()
    {
        using var empty = new TempFolder();

        _reader.Fail(TextWithFallback, keyring => keyring.Store = (context, service, user) =>
            LinuxKeyring.Read(context, Path.Combine(empty.Path, "secret-tool"), service, user)).Should()
            .Contain("the command 'secret-tool' is not found.").And.Contain("libsecret-tools").And
            .Contain("https://dragoant.github.io/Configuration/keyring/");
    }

    [ContainerFact]
    public async Task A_real_entry_is_read()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var container = await KeyringContainer.StartNew(cancellation);
        _answer = arguments => container.SecretTool(arguments, cancellation).GetAwaiter().GetResult();
        string[] passwords = ["hunter2", "ab;cd", "ü", "a space at the end ", "a line break at the end\n"];

        foreach (var password in passwords)
        {
            var service = $"da-config-test-{Guid.NewGuid():N}";
            await container.Store(service, "Robin Poe", password, cancellation);

            _reader.Read($"~{{keyring({service}, Robin Poe)}}", UseFake).Should().Be(password);
            _reader.Read($"~{{keyring({service}, other) ?? dev}}", UseFake).Should().Be("dev");
        }

        // Without "--" the tool prints its help for these names, with exit code 0.
        foreach (var (service, user) in new[] { ("contoso", "-h"), ("--help", "Robin Poe") })
        {
            _reader.Read($"~{{keyring({service}, {user}) ?? dev}}", UseFake).Should().Be("dev");
            await container.Store(service, user, "hunter2", cancellation);
            _reader.Read($"~{{keyring({service}, {user})}}", UseFake).Should().Be("hunter2");
        }

        await container.Store("no-user", user: null, "hunter2", cancellation);
        _reader.Read("~{keyring(no-user)}", UseFake).Should().Be("hunter2");
        _reader.Read("~{keyring(missing) ?? dev}", UseFake).Should().Be("dev");

        string[] users = ["a", "b", "c"];
        foreach (var user in users)
            await container.Store("many", user, $"password of {user}", cancellation);
        users.Select(user => $"password of {user}").Should().Contain(_reader.Read("~{keyring(many)}", UseFake));
    }

    private void UseFake(KeyringExtension keyring) =>
        keyring.Store = (context, service, user) => LinuxKeyring.Read(context, _secretTool.File, service, user);
}
