namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Its own class, so that both containers start at the same time.</summary>
public sealed class LockedKeyringTests
{
    [ContainerFact]
    public async Task A_locked_keyring_is_an_error()
    {
        const string text = "~{keyring(contoso, Robin Poe) ?? dev}";
        var cancellation = TestContext.Current.CancellationToken;
        await using var container = await KeyringContainer.StartNew(cancellation);
        using var reader = new ExtensionReader<KeyringExtension>();
        using var secretTool = new FakeCommand(
            "secret-tool",
            arguments => container.SecretTool(arguments, cancellation).GetAwaiter().GetResult());
        await container.Store("contoso", "Robin Poe", "hunter2", cancellation);
        reader.Read(text, UseContainer).Should().Be("hunter2");

        await container.Lock(cancellation);

        reader.Fail(text, UseContainer).Should().Contain("the keyring is locked.");
        reader.Fail("~{keyring(contoso) ?? dev}", UseContainer).Should().Contain("the keyring is locked.");

        void UseContainer(KeyringExtension keyring) =>
            keyring.Store = (context, service, user) => LinuxKeyring.Read(context, secretTool.File, service, user);
    }
}
