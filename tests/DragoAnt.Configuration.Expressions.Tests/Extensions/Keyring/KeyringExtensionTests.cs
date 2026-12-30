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

    [Fact]
    public void The_login_and_the_password_come_from_the_same_name()
    {
        var value = _reader.Read("User Id=~{keyring-user(my-db) | conn}; Password=~{keyring(my-db) | conn}", keyring =>
        {
            keyring.Store = (_, service, user) => $"password-of-{service}{user}";
            keyring.UserStore = (_, service) => $"login;of-{service}";
        });

        value.Should().Be("User Id=\"login;of-my-db\"; Password=password-of-my-db");
    }

    [Fact]
    public void The_login_is_read_once_and_is_not_in_the_log()
    {
        var calls = 0;

        var value = _reader.Read("~{keyring-user(contoso)} ~{keyring-user(contoso)}", keyring => keyring.UserStore = (_, _) =>
        {
            calls++;
            return ExtensionReader<KeyringExtension>.Secret;
        });

        value.Should().Be("hunter2 hunter2");
        calls.Should().Be(1);
        _reader.Entries.Should().Contain(entry => entry.Text.Contains("replaced ~{keyring-user(contoso)}"));
    }

    [Fact]
    public void The_login_has_the_timeout_of_the_extension() =>
        _reader.Fail("~{keyring-user(contoso)}", keyring =>
        {
            keyring.FunctionTimeout = TimeSpan.FromMilliseconds(100);
            keyring.UserStore = (context, _) =>
            {
                context.CancellationToken.WaitHandle.WaitOne();
                throw new OperationCanceledException();
            };
        }).Should().Contain("took longer than 0.1 s");

    [Fact]
    public void The_login_needs_a_name() =>
        _reader.Fail("~{keyring-user('') ?? dev}", keyring => keyring.UserStore = (_, _) => "never").Should()
            .Contain("the name is empty.").And.Contain("~{keyring-user(contoso)}");

    [Fact]
    public void The_login_takes_one_argument() =>
        _reader.Fail("~{keyring-user(contoso, Robin Poe)}", keyring => keyring.UserStore = (_, _) => "never").Should()
            .Contain("The function takes 1.");
}
