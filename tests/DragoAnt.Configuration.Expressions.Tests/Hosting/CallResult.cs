using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>What happens to an expression after the call on a configuration builder.</summary>
internal static class CallResult
{
    public const string Replaced = "replaced";
    public const string NotCertain = "environment-not-certain";

    /// <summary>Gives "replaced", "not-local: Production" with the environment of the error, or the id of another error.</summary>
    public static string Of(IConfigurationBuilder builder, Action<ExpressionOptions>? configure = null)
    {
        var runs = 0;
        try
        {
            builder.AddInMemoryCollection([new("Db", "~{stand}")]);
            builder.AddExpressions(o =>
            {
                o.AddFunc("stand", _ => $"abc-{++runs}");
                configure?.Invoke(o);
            });
            builder.Build()["Db"].Should().Be("abc-1");
            return Replaced;
        }
        catch (ExpressionException error)
        {
            runs.Should().Be(0, "no function may run");
            var name = Regex.Match(error.Message, "in the environment '(?<name>[^']*)'");
            return name.Success ? $"{error.Code}: {name.Groups["name"].Value}" : error.Code;
        }
    }
}
