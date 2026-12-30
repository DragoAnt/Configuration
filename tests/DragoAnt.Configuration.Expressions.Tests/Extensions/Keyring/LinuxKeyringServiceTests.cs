namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Linux has the tool, but nothing that answers it, as on a server: then this machine cannot use a keyring.</summary>
public sealed class LinuxKeyringServiceTests : IDisposable
{
    private const string NoSession = "secret-tool: Cannot autolaunch D-Bus without X11 $DISPLAY\n";
    private const string Translated = "secret-tool: hunter2 kann nicht gestartet werden\n";

    private readonly ExtensionReader<KeyringExtension> _reader = new();
    private readonly FakeCommand _secretTool;
    private Func<string[], Reply> _answer = _ => new(1, "", NoSession);

    public LinuxKeyringServiceTests() => _secretTool = new("secret-tool", arguments => _answer(arguments));

    public static TheoryData<string> Functions => ["~{keyring(kölner)}", "~{keyring(kölner, Zoë) ?? dev}", "~{keyring-user(kölner) ?? dev}"];

    public void Dispose()
    {
        _secretTool.Dispose();
        _reader.Dispose();
    }

    [Theory]
    [InlineData(NoSession)]
    [InlineData("secret-tool: Cannot spawn a message bus without a machine-id: hunter2")]
    [InlineData("secret-tool: Failed to execute child process “dbus-launch” (No such file or directory)")]
    [InlineData("secret-tool: Could not connect: No such file or directory")]
    [InlineData("secret-tool: The name org.freedesktop.secrets was not provided by any .service files")]
    public void Each_text_that_says_so_is_store_unavailable(string error)
    {
        _answer = _ => new(1, "", error);

        CheckUnavailable("~{keyring(contoso) ?? dev}");
        CheckUnavailable("~{keyring-user(contoso) ?? dev}");

        _secretTool.Calls.Should().HaveCount(2, "a known text needs no second call");
    }

    [Theory]
    [MemberData(nameof(Functions))]
    public void A_translated_text_is_asked_for_again_in_english(string text)
    {
        _answer = arguments => new(1, "", IsQuestion(arguments) ? NoSession : Translated);

        CheckUnavailable(text);

        _secretTool.Calls.Should().HaveCount(2);
        _secretTool.Locales[1].Should().Be("C");
    }

    // In the locale C the tool refuses a name with other letters than ASCII.
    [Theory]
    [MemberData(nameof(Functions))]
    public void Only_the_question_in_english_changes_the_locale(string text)
    {
        _answer = _ => new(0, "[/1]\n", "attribute.service = kölner\nattribute.username = Zoë\n");

        _reader.Read(text, UseFake).Should().NotBeNullOrEmpty();

        _secretTool.Locales.Should().Equal(Environment.GetEnvironmentVariable("LC_ALL") ?? "");
    }

    [Theory]
    [InlineData(1, "secret-tool: hunter2")]
    [InlineData(2, NoSession)]
    public void Another_failure_is_not_store_unavailable(int exitCode, string error)
    {
        _answer = _ => new(exitCode, "", error);

        _reader.Fail("~{keyring(contoso)}", UseFake).Should().EndWith("#function-stopped");
        _reader.Fail("~{keyring-user(contoso)}", UseFake).Should().EndWith("#function-stopped");
    }

    [ContainerFact]
    public async Task The_real_tool_without_a_keyring_is_store_unavailable()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var container = await KeyringContainer.StartNew(cancellation);
        var replies = new List<Reply>();

        foreach (var call in new[] { container.SecretToolWithoutSession, container.SecretToolAfterSession, container.SecretToolWithoutService })
        {
            _answer = arguments =>
            {
                // The locale of the machine that runs the tests must not count.
                var locale = IsQuestion(arguments) ? _secretTool.Locales[^1] : "";
                replies.Add(call(arguments, locale, cancellation).GetAwaiter().GetResult());
                return replies[^1];
            };

            CheckUnavailable("~{keyring(contoso, Robin Poe) ?? dev}", replies);
            CheckUnavailable("~{keyring-user(contoso) ?? dev}", replies);
        }

        _secretTool.Locales.Should().Contain("C", "the tool has translated at least one text");
    }

    private static bool IsQuestion(string[] arguments) => arguments is ["lookup", "--", "service", "none"];

    private void CheckUnavailable(string text, List<Reply>? replies = null) => _reader.Fail(text, UseFake).Should()
        .Contain("failed: no keyring service runs in this session.", "the tool gave {0}", string.Join(" | ", replies ?? [])).And
        .Contain("https://dragoant.github.io/Configuration/keyring/").And.EndWith("#store-unavailable");

    private void UseFake(KeyringExtension keyring)
    {
        keyring.Store = (context, service, user) => LinuxKeyring.Read(context, _secretTool.File, service, user);
        keyring.UserStore = (context, service) => LinuxKeyring.ReadUser(context, _secretTool.File, service);
    }
}
