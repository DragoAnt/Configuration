namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The argument of keyring-user can be a secret, so no error and no log entry has it; the reader checks both.</summary>
public sealed class KeyringUserSecretTests : IDisposable
{
    private const string Quoted = "~{keyring-user('hunter2')}";
    private const string Computed = "~{keyring-user(~{name})}";
    private const string Service = "attribute.service = x\n";

    private readonly ExtensionReader<KeyringExtension> _reader = new();
    private readonly FakeCommand _tool;
    private Reply _answer = new(0);

    public KeyringUserSecretTests() => _tool = new("tool", _ => _answer);

    public static TheoryData<string> Texts => [Quoted, Computed];

    public void Dispose()
    {
        _tool.Dispose();
        _reader.Dispose();
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void Linux_does_not_show_the_name_of_a_missing_entry(string text)
    {
        Check(text, UseLinux).Should()
            .Contain("the entry of the keyring does not exist.").And
            .Contain("run secret-tool store --label=NAME service NAME username LOGIN in a terminal").And
            .NotContain("<");
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void Linux_does_not_show_the_name_of_an_entry_without_a_login(string text)
    {
        _answer = new(0, "", Service);

        Check(text, UseLinux).Should()
            .Contain("the entry of the keyring has no login.").And
            .Contain("run secret-tool clear service NAME, then secret-tool store --label=NAME service NAME username LOGIN").And
            .NotContain("<");
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void Linux_does_not_show_the_name_of_entries_with_different_logins(string text)
    {
        _answer = new(0, "", $"{Service}attribute.username = a\n{Service}attribute.username = b\n");

        Check(text, UseLinux).Should().Contain("different logins for this service");
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void MacOS_does_not_show_the_name_of_a_missing_entry(string text)
    {
        _answer = new(44);

        Check(text, UseMac).Should()
            .Contain("the entry of the keyring does not exist.").And
            .Contain("run security add-generic-password -s NAME -a LOGIN -w in a terminal").And
            .NotContain("<");
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void MacOS_does_not_show_the_name_of_an_entry_without_a_login(string text)
    {
        Check(text, UseMac).Should()
            .Contain("the entry of the keyring has no login.").And
            .Contain("run security delete-generic-password -s NAME, then security add-generic-password -s NAME -a LOGIN -w").And
            .NotContain("<");
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void Windows_does_not_show_the_name_of_a_missing_entry(string text)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs the Windows Credential Manager.");

        Check(text, _ => { }).Should()
            .Contain("the entry of the keyring does not exist.").And
            .Contain("run cmdkey /generic:NAME /user:LOGIN /pass in a terminal").And
            .NotContain("<");
    }

    private string Check(string text, Action<KeyringExtension> use)
    {
        _reader.Read($"{text[..^1]} ?? none}}", keyring =>
        {
            Configure(keyring);
            keyring.FallbackOnFailure = true;
        }).Should().Be("none");
        var isLogged = _reader.Entries.Any(entry => entry.Id == 3);

        var message = _reader.Fail(text, Configure);
        isLogged.Should().Be(!message.EndsWith("#no-value", StringComparison.Ordinal), "only a failure has its reason in the log");
        return message;

        void Configure(KeyringExtension keyring)
        {
            keyring.AddFunc("name", _ => ExtensionReader<KeyringExtension>.Secret);
            use(keyring);
        }
    }

    private void UseLinux(KeyringExtension keyring) =>
        keyring.UserStore = (context, service) => LinuxKeyring.ReadUser(context, _tool.File, service);

    private void UseMac(KeyringExtension keyring) =>
        keyring.UserStore = (context, service) => MacKeyring.ReadUser(context, _tool.File, service);
}
