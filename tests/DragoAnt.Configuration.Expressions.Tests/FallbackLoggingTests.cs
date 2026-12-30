using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class FallbackLoggingTests : IDisposable
{
    private readonly EvaluatorHost _host = new();
    private readonly RecordingLoggerProvider _log = new();
    private readonly ILoggerFactory _factory;

    public FallbackLoggingTests()
    {
        _factory = _log.CreateFactory();
        _host.Options.LoggerFactory = _factory;
    }

    private IEnumerable<string> Texts => _log.Entries.Select(entry => entry.Text);

    public void Dispose() => _factory.Dispose();

    [Fact]
    public void Two_expressions_with_the_same_masked_text_both_write_their_warning()
    {
        _host.Options.AddExtension<ContosoExtension>(x =>
        {
            x.FallbackOnFailure = true;
            x.AddFunc("store", (_, name) => throw (name == "a" ? new InvalidDataException() : new TimeoutException()));
        });
        _host.Values["X"] = "~{store('a') ?? x}";
        _host.Values["Y"] = "~{store('b') ?? y}";
        _host.Options.AddFunc("key", (_, name) => name);

        for (var index = 0; index < 2; index++)
        {
            _host.Evaluate("~{store('a') ?? x};~{store('b') ?? y}", "Db").Should().Be("x;y");
            _host.Evaluate("~{config(~{key(X)})}~{config(~{key(Y)})}", "Computed").Should().Be("xy");
        }

        const string text = "~{store(***) ?? ***} uses its fallback in the text (??), because the function failed with";
        Texts.Where(entry => entry.Contains(text)).Select(entry => entry[..entry.IndexOf('.')]).Should().Equal(
            $"Db: {text} InvalidDataException",
            $"Db: {text} TimeoutException",
            $"Computed: {text} InvalidDataException",
            $"Computed: {text} TimeoutException");
    }

    [Fact]
    public void A_failed_fallback_in_code_is_named_in_the_warning()
    {
        _host.Options.AddExtension<ContosoExtension>(x =>
        {
            x.FallbackOnFailure = true;
            x.AddFunc("stand", _ => null).AddFallback("stand", _ => throw new InvalidDataException("hunter2"));
        });

        _host.Evaluate("~{stand ?? x}", "Db").Should().Be("x");

        Texts.Should().ContainSingle().Which.Should().StartWith(
            "Db: ~{stand ?? ***} uses its fallback in the text (??), because the function failed in its fallback with InvalidDataException.");
    }
}
