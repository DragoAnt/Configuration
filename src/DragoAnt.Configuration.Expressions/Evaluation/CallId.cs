using System.Globalization;
using System.Text;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

/// <summary>Identifies a call: the name of the function and its arguments.</summary>
internal static class CallId
{
    public static string Of(FunctionEntry function, IReadOnlyList<string> arguments)
    {
        var id = new StringBuilder(function.Name);
        foreach (var argument in arguments)
            id.Append(CultureInfo.InvariantCulture, $"|{argument.Length}|{argument}");
        return id.ToString();
    }
}
