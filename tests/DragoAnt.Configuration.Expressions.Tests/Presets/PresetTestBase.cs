using System.Text;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests.Presets;

/// <summary>A configuration whose key Preset chooses the preset.</summary>
public abstract class PresetTestBase(IConfigurationBuilder builder) : IDisposable
{
    private readonly TempFolder _temp = new();
    private int _runs;

    protected IConfigurationBuilder Builder { get; } = builder;

    protected int Runs => _runs;

    public void Dispose()
    {
        _temp.Dispose();
        GC.SuppressFinalize(this);
    }

    protected static ExpressionException Fail(Func<object?> read) => read.Should().Throw<ExpressionException>().Which;

    protected static ExpressionException Fail(IConfiguration configuration, string key) => Fail(() => configuration[key]);

    protected static ExpressionException FailVerify(IConfiguration configuration)
    {
        var verify = configuration.VerifyExpressions;
        return verify.Should().Throw<ExpressionException>().Which;
    }

    protected void AddValue(string key, string? value) => Builder.AddInMemoryCollection([new(key, value)]);

    protected void AddJson(string json) => Builder.AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    protected IConfigurationRoot BuildWith(string? preset, ExpressionMode mode = ExpressionMode.Expand)
    {
        AddValue("Preset", preset);
        return Build(mode);
    }

    protected IConfigurationRoot Build(ExpressionMode mode = ExpressionMode.Expand)
    {
        AddExpressions(mode);
        return Builder.Build();
    }

    protected void AddExpressions(ExpressionMode mode = ExpressionMode.Expand) => Builder.AddExpressions(mode, o => o
        .UsePresets("Preset")
        .AddFunc("stand", _ => $"f{++_runs}")
        .AddFunc("none", _ => null)
        .AddFunc("echo", (_, text) => text));

    // The file is moved into place, so a reader never sees half of it.
    protected string WriteJson(string json)
    {
        var file = Path.Combine(_temp.Path, "appsettings.json");
        File.WriteAllText($"{file}.new", json);
        File.Move($"{file}.new", file, overwrite: true);
        return file;
    }
}
