namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A store that this machine cannot use has its own code, so a program can skip it or ask for it.</summary>
public sealed class UnavailableTests
{
    private readonly EvaluatorHost _host = new();

    [Fact]
    public void The_error_shows_the_place_and_both_texts()
    {
        _host.Options.AddFunc("store", (ctx, _) => throw ctx.Unavailable("the contoso store is not installed.", "install it."));

        var error = _host.Fail("a ~{store('hunter2') ?? b}", "Db");

        error.Code.Should().Be("store-unavailable");
        error.Message.Should().StartWith(
            "Db: ~{store(***) ?? ***} failed: the contoso store is not installed. Source: test.json. Fix: install it. Docs: https://").And
            .EndWith("#store-unavailable");
    }

    [Fact]
    public void A_fallback_replaces_it_like_every_failure()
    {
        using var log = new RecordingLoggerProvider();
        using var factory = log.CreateFactory();
        _host.Options.LoggerFactory = factory;
        _host.Options
            .AddFunc("code", ctx => throw ctx.Unavailable("it is not installed.", "install it.")).AddFallback("code", _ => "typed")
            .AddExtension<ContosoExtension>(x =>
            {
                x.FallbackOnFailure = true;
                x.AddFunc("text", ctx => throw ctx.Unavailable("it is not installed.", "install it."));
            });

        _host.Evaluate("~{code} ~{text ?? dev}").Should().Be("typed dev");

        log.Entries.Should().HaveCount(2).And.OnlyContain(entry => entry.Id == 3 && entry.Text.Contains("failed: it is not installed."));
    }

    [Theory]
    [InlineData("", "fix")]
    [InlineData("problem", " ")]
    public void Both_texts_are_needed(string problem, string fix)
    {
        var context = new ExpressionContext("root", TestContext.Current.CancellationToken);

        var make = () => context.Unavailable(problem, fix);

        make.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_system_without_a_keyring_cannot_use_it()
    {
        using var reader = new ExtensionReader<KeyringExtension>();

        reader.Fail("~{keyring(contoso) ?? dev}", keyring => keyring.Store = (context, _, _) => throw KeyringExtension.NoKeyring(context)).Should()
            .Contain("this system has no keyring that can be read.").And.EndWith("#store-unavailable");
    }

    [Theory]
    [InlineData(1312, "this logon session has no Windows credentials.", "store-unavailable")]
    [InlineData(5, "Windows did not give the entry (error 5).", "function-stopped")]
    public void A_windows_session_without_credentials_cannot_use_them(int number, string problem, string code)
    {
        Exception? failure = null;
        if (OperatingSystem.IsWindows())
            failure = WindowsKeyring.Failed(new(null, TestContext.Current.CancellationToken), number);
        else
            Assert.Skip("Needs the Windows Credential Manager.");
        _host.Options.AddFunc("store", _ => throw failure!);

        var error = _host.Fail("~{store}");

        error.Code.Should().Be(code);
        error.Message.Should().Contain(problem);
    }
}
