namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class KeyringExtensionTests : IDisposable
{
    private readonly ExtensionReader<KeyringExtension> _reader = new();

    public void Dispose() => _reader.Dispose();

    [Fact]
    public void The_name_is_a_constant() => KeyringExtension.Names.Keyring.Should().Be("keyring");

    [Theory]
    [InlineData("~{keyring('', hunter)}")]
    [InlineData("~{keyring(contoso, '')}")]
    [InlineData("~{keyring('', '') ?? hunter2}")]
    public void Both_arguments_are_needed(string text) =>
        _reader.Fail(text, keyring => keyring.Store = (_, _, _) => "never").Should()
            .Contain("the service or the user is empty.").And.Contain("~{keyring(contoso, Robin Poe)}");

    [Fact]
    public void A_fallback_in_code_gets_both_arguments()
    {
        var value = _reader.Read("~{keyring(contoso, Robin Poe)}", keyring =>
        {
            keyring.Store = (_, _, _) => null;
            keyring.AddFallback(KeyringExtension.Names.Keyring, (_, service, user) => $"{user} at {service}");
        });

        value.Should().Be("Robin Poe at contoso");
    }
}
