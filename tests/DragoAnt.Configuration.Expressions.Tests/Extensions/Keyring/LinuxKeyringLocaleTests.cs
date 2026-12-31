namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Linux without a language, as in a service or over ssh: the real tool then writes '*' for other letters than ASCII.</summary>
public sealed class LinuxKeyringLocaleTests : IDisposable
{
    private readonly ExtensionReader<KeyringExtension> _reader = new();
    private readonly FakeCommand _secretTool;
    private Func<string[], Reply> _answer = _ => new(0);

    public LinuxKeyringLocaleTests() => _secretTool = new("secret-tool", arguments => _answer(arguments));

    public void Dispose()
    {
        _secretTool.Dispose();
        _reader.Dispose();
    }

    [ContainerFact]
    public async Task Letters_that_are_not_ascii_are_read_without_a_language()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var container = await KeyringContainer.StartNew(cancellation);
        await container.Store("größe", "Zoë 做", "pwd-做", cancellation);
        _answer = arguments => container.SecretToolWithoutLanguage(arguments, _secretTool.Charsets[^1], cancellation).GetAwaiter().GetResult();

        _reader.Read("~{keyring(größe)}", UseFake).Should().Be("pwd-做");
        _reader.Read("~{keyring(größe, Zoë 做)}", UseFake).Should().Be("pwd-做");
        _reader.Read("~{keyring-user(größe)}", UseFake).Should().Be("Zoë 做");
    }

    private void UseFake(KeyringExtension keyring)
    {
        keyring.Store = (context, service, user) => LinuxKeyring.Read(context, _secretTool.File, service, user);
        keyring.UserStore = (context, service) => LinuxKeyring.ReadUser(context, _secretTool.File, service);
    }
}
