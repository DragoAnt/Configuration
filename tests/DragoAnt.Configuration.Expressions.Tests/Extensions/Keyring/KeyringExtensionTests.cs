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

    [Theory]
    [InlineData("~{keyring('')}")]
    [InlineData("~{keyring('') ?? hunter2}")]
    public void The_name_is_needed(string text) =>
        _reader.Fail(text, keyring => keyring.Store = (_, _, _) => "never").Should()
            .Contain("the name is empty.").And.Contain("~{keyring(contoso)}");

    [Theory]
    [InlineData("~{keyring}", 0)]
    [InlineData("~{keyring()}", 0)]
    [InlineData("~{keyring(a, b, c) ?? hunter2}", 3)]
    public void Another_number_of_arguments_is_an_error_that_shows_both_forms(string text, int count) =>
        _reader.Fail(text, keyring => keyring.Store = (_, _, _) => "never").Should()
            .Contain($"it has {count} arguments.").And
            .Contain("~{keyring(name)}").And.Contain("~{keyring(service, user)}");

    [Theory]
    [InlineData("~{keyring(contoso)}", "contoso")]
    [InlineData("~{keyring(contoso, Robin Poe)}", "contoso+Robin Poe")]
    public void A_fallback_in_code_gets_the_arguments_of_both_forms(string text, string expected)
    {
        var value = _reader.Read(text, keyring =>
        {
            keyring.Store = (_, _, _) => null;
            keyring.AddFallbackAny(KeyringExtension.Names.Keyring, (_, arguments) => string.Join('+', arguments));
        });

        value.Should().Be(expected);
    }
}
