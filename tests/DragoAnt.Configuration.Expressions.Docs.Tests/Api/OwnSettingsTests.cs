using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>All settings of the package are keys of its one section, and one file builds these keys.</summary>
public sealed partial class OwnSettingsTests
{
    internal const string KeyBuilder = "src/DragoAnt.Configuration.Expressions/Registration/PackageSection.cs";

    // A setting of the package is a key in its section, so a name here belongs to another tool.
    private static readonly string[] VariablesOfOtherTools =
    [
        "GIT_DIR", "GIT_COMMON_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_OBJECT_DIRECTORY", "GIT_ALTERNATE_OBJECT_DIRECTORIES", "CHARSET",
        "PATH", "HOME", "LC_ALL", "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY", "VAULT_ADDR", "VAULT_TOKEN",
        "AWS_ACCESS_KEY_ID", "AWS_WEB_IDENTITY_TOKEN_FILE", "AWS_PROFILE", "DOTNET_", "ASPNETCORE_", "DOTNET_ENVIRONMENT", "ASPNETCORE_ENVIRONMENT",
    ];

    private static readonly string[] ReadersOfVariables =
    [
        "src/DragoAnt.Configuration.Expressions.Aws/AwsLogin.cs",
        "src/DragoAnt.Configuration.Expressions/CommandRunner.cs",
        "src/DragoAnt.Configuration.Expressions/Compatibility/HttpCompatibility.cs",
        "src/DragoAnt.Configuration.Expressions/Extensions/Environment/EnvironmentExtension.cs",
        "src/DragoAnt.Configuration.Expressions/Extensions/Vault/VaultExtension.cs",
        "src/DragoAnt.Configuration.Expressions/Hosting/FoundHost.cs",
    ];

    [Fact]
    public void One_file_builds_the_keys_of_the_package() =>
        Repository.Sources.Where(file => TextsIn(file.Text).Any(text => SettingKey().IsMatch(text)))
            .Select(file => file.Path).Should().Equal(KeyBuilder);

    [Fact]
    public void Only_variables_of_other_tools_are_read()
    {
        Repository.Sources.Where(file => TokensOf(file.Text).Any(token => VariableReader().IsMatch(token.ValueText)))
            .Select(file => file.Path).Should().BeEquivalentTo(ReadersOfVariables);

        // HEAD is a file of git, and Db__Main is the example in a text of the log.
        Repository.Sources.SelectMany(file => TextsIn(file.Text)).SelectMany(text => VariableName().Matches(text)).Select(name => name.Value)
            .Distinct().Should().BeEquivalentTo([.. VariablesOfOtherTools, "HEAD", "Db__Main"]);
    }

    [Theory]
    [InlineData("var a = \"Vars\";", true)]
    [InlineData("var a = $\"{b}:Presets\";", true)]
    [InlineData("var a = $\"GitBranch:{b}\";", true)]
    [InlineData("var a = $\"Presets: {b}\"; // Vars", false)]
    public void A_key_of_the_package_is_found_in_code(string code, bool isFound) =>
        TextsIn(code).Any(text => SettingKey().IsMatch(text)).Should().Be(isFound);

    private static IEnumerable<string> TextsIn(string code) => TokensOf(code)
        .Where(token => token.Kind() is SyntaxKind.StringLiteralToken or SyntaxKind.InterpolatedStringTextToken)
        .Select(token => token.ValueText);

    private static IEnumerable<SyntaxToken> TokensOf(string code) => CSharpSyntaxTree.ParseText(code).GetRoot().DescendantTokens();

    [GeneratedRegex(@"(^|:)(ConfigurationExpressions|Vars|Presets?|GitBranch)(:\S|:?$)")]
    private static partial Regex SettingKey();

    [GeneratedRegex("^(GetEnvironmentVariables?|ExpandEnvironmentVariables)$")]
    private static partial Regex VariableReader();

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]{2,}$|\w+__\w*|\w*__\w+")]
    private static partial Regex VariableName();
}
