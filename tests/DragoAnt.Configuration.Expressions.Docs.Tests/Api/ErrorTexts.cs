using System.Reflection;
using DragoAnt.Configuration.Expressions.Parsing;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>The text of each error in Errors.cs, made with sample arguments.</summary>
internal static class ErrorTexts
{
    private const string Docs = " Docs: ";

    private static readonly IReadOnlyDictionary<string, Exception> Errors = typeof(Expressions.Errors)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Where(method => typeof(Exception).IsAssignableFrom(method.ReturnType))
        .ToDictionary(method => method.Name, Create, StringComparer.Ordinal);

    public static IReadOnlyDictionary<string, string> ByMethod { get; } =
        Errors.ToDictionary(error => error.Key, error => error.Value.Message, StringComparer.Ordinal);

    public static IReadOnlyList<string> Anchors { get; } =
        [.. ByMethod.Values.Select(AnchorOf).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>The methods whose code is not the anchor of the link; an exception of .NET has the code in its data.</summary>
    public static IEnumerable<string> WithWrongCode => Errors
        .Where(error => CodeOf(error.Value) != AnchorOf(error.Value.Message))
        .Select(error => $"{error.Key}: '{CodeOf(error.Value)}'");

    private static string? CodeOf(Exception error) => error is ExpressionException own ? own.Code : error.Data["Code"] as string;

    private static string AnchorOf(string text) => text[(text.LastIndexOf('#') + 1)..];

    private static Exception Create(MethodInfo method)
    {
        var arguments = method.GetParameters().Select(parameter => Sample(parameter.ParameterType)).ToArray();
        return (Exception)method.Invoke(null, arguments)!;
    }

    public static bool HasFixAndLink(string text) =>
        text.Contains(" Fix: ", StringComparison.Ordinal)
        && text.Contains($"{Docs}{SiteLinks.Site}errors/#", StringComparison.Ordinal)
        && AnchorOf(text).Length > 0;

    private static object Sample(Type type) => type switch
    {
        _ when type == typeof(string) => "abc-50",
        _ when type.IsAssignableFrom(typeof(string[])) => new[] { "abc-50" },
        _ when type == typeof(int) || type == typeof(int?) => 1,
        _ when type == typeof(bool) => false,
        _ when type == typeof(TimeSpan) => TimeSpan.FromSeconds(30),
        _ when type == typeof(ErrorPlace) => new ErrorPlace("Main", "appsettings.json", "~{stand}"),
        _ when type == typeof(ErrorDetail) => Expressions.Errors.ContentRootNotSet().Detail!,
        _ when type == typeof(SyntaxError) => new SyntaxError(0, "A name is expected."),
        _ => throw new NotSupportedException($"Add a sample for {type}."),
    };
}
