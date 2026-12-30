using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>An overflow of the stack ends the process: with a wrong limit the whole test run ends here.</summary>
public sealed class StackTests
{
    // A thread of ASP.NET on .NET Framework has 256 KB; the rest is for the code of the application.
    private const int SmallStack = 192 * 1024;

    [Theory]
    [InlineData("~{config(K#)}", 33)]
    [InlineData("~{read(K#)}", 33)]
    [InlineData("~{config(~{f(K#)})}", 32)]
    [InlineData("~{f(~{f(~{f(~{config(K#)})})})}", 9)]
    [InlineData("~{none ?? ~{none ?? ~{none ?? ~{config(K#)}}}}", 9)]
    public void Thirty_two_levels_work_on_a_small_stack(string text, int keys) =>
        Read(text, keys).Should().Be("end");

    [Theory]
    [InlineData("~{config(K#)}", "#config-chain")]
    [InlineData("~{read(K#)}", "#config-chain")]
    [InlineData("~{config(~{f(K#)})}", "#computed-key")]
    [InlineData("~{f(~{f(~{f(~{config(K#)})})})}", "#config-chain")]
    [InlineData("~{none ?? ~{none ?? ~{none ?? ~{config(K#)}}}}", "#config-chain")]
    public void More_levels_are_an_error_and_no_overflow_on_a_small_stack(string text, string anchor) =>
        Read(text, keys: 300).Should().EndWith(anchor);

    /// <summary>Reads the first key of a chain on a small stack; each key has the text, with the number of the next key for #.</summary>
    private static string? Read(string text, int keys)
    {
        IConfigurationRoot? root = null;
        root = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Preset", "a"), new("ConfigurationExpressions:Presets:a:X", "1"), new($"K{keys}", "end")])
            .AddInMemoryCollection(Enumerable.Range(1, keys - 1).Select(index => new KeyValuePair<string, string?>(
                $"K{index}",
                text.Replace("#", (index + 1).ToString(CultureInfo.InvariantCulture)))))
            .AddExpressions(ExpressionMode.Expand, o => o
                .UsePresets("Preset")
                .AddFunc("f", (_, argument) => argument)
                .AddFunc("none", _ => null)
                .AddFunc("read", (_, key) => root![key]))
            .Build();

        string? result = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    result = root["K1"];
                }
                catch (ExpressionException error)
                {
                    result = error.Message;
                }
            },
            SmallStack);
        thread.Start();
        thread.Join();
        return result;
    }
}
