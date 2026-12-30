using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using DragoAnt.Configuration.Expressions.Parsing;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>The tables of the reference page have a row for everything that the code has.</summary>
public sealed class ReferenceTests
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly List<Type> Extensions =
    [
        .. Assemblies.Packages.SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => type.IsSubclassOf(typeof(ExpressionExtension)) && !type.IsAbstract),
    ];

    private readonly ExpressionOptions _options = new();

    [Fact]
    public void Every_function_has_a_row_with_its_constant_and_its_extension()
    {
        var functions = from type in Extensions
                        from field in type.GetNestedType("Names")!.GetFields()
                        select $"{field.GetRawConstantValue()}: {type.Name}.Names.{field.Name}, {type.Name}";

        Rows("Functions").Select(row => $"{NameOf(row[0])}: {row[2]}, {row[3]}").Should().BeEquivalentTo(functions.Concat(
        [
            $"{Names.Var}: none, nothing",
            $"{Names.Config}: none, nothing",
            $"{Names.Preset}: none, o.UsePresets()",
        ]));
    }

    [Fact]
    public void Every_format_has_a_row_with_its_switch()
    {
        var all = _options.Registry.FormatNames;
        _options.UseTextFormats = false;

        Rows("Formats").Select(row => (row[0], row[2])).Should().Equal(all.Select(name => (
            name,
            _options.Registry.FormatNames.Contains(name) ? "o.UseEscapeFormats" : "o.UseTextFormats")));
    }

    [Fact]
    public void Every_option_has_a_row_with_its_default() => Rows("Options").Select(row => $"{row[0]} = {row[1]}").Should().BeEquivalentTo(
        typeof(ExpressionOptions).GetProperties().Select(option => $"o.{option.Name} = {Describe(option.GetValue(_options))}"));

    [Fact]
    public void Every_setting_of_an_extension_has_a_row_with_its_default()
    {
        var all = SettingsOf(typeof(ExpressionExtension), new KeyringExtension()).Concat(Extensions
            .SelectMany(type => SettingsOf(type, Activator.CreateInstance(type)!)));

        Rows("Settings of the extensions").Select(row => $"{row[0]} = {row[1]}").Should().BeEquivalentTo(all);
    }

    [Fact]
    public void Every_call_has_a_row_that_says_if_an_extension_has_it_too()
    {
        var inExtension = typeof(ExpressionExtension<>).GetMethods(Declared).Where(method => method.IsPublic).Select(method => method.Name).ToHashSet();
        var calls = typeof(ExpressionOptions).GetMethods(Declared).Where(method => method is { IsPublic: true, IsSpecialName: false })
            .Select(method => method.Name).Distinct();

        Rows("Calls").Select(row => $"{row[0]}, {row[2]}").Should().BeEquivalentTo(
            calls.Select(name => $"{name}, {(inExtension.Contains(name) ? "yes" : "no")}"));
    }

    [Theory]
    [InlineData("Functions")]
    [InlineData("Formats")]
    [InlineData("Options")]
    [InlineData("Settings of the extensions")]
    [InlineData("Calls")]
    public void Every_row_has_a_link(string section) =>
        Rows(section).Should().NotBeEmpty().And.OnlyContain(row => row.Last().Contains("]("));

    private static IEnumerable<string> SettingsOf(Type type, object extension) =>
        from setting in type.GetProperties(Declared)
        let getter = setting.GetMethod!
        where setting.SetMethod is { IsPublic: true } || (getter.IsFamily && getter.IsVirtual && getter.GetBaseDefinition() == getter)
        select $"{type.Name}.{setting.Name} = {Describe(setting.GetValue(extension))}";

    private static string Describe(object? value) => value switch
    {
        null => "null",
        bool => value.ToString()!.ToLowerInvariant(),
        Enum => $"{value.GetType().Name}.{value}",
        TimeSpan time => $"{time.TotalSeconds} seconds",
        string text => text,
        IEnumerable list => string.Join(", ", list.Cast<object>()) is { Length: > 0 } items ? items : "empty",
        _ => value.ToString()!,
    };

    private static string NameOf(string expression) => Regex.Match(expression, @"^~\{(?<name>[a-z0-9-]+)").Groups["name"].Value;

    private static IEnumerable<string[]> Rows(string heading) =>
        Repository.SitePages.TryGetValue("reference.md", out var page)
            ? page.Text.Split($"\n## {heading}\n")[1].Split("\n## ")[0].Split('\n')
                .Where(line => line.StartsWith("| `", StringComparison.Ordinal))
                .Select(line => line.Trim('|', ' ').Split(" | ").Select(cell => cell.Contains("](") ? cell : cell.Trim('`')).ToArray())
            : [];
}
