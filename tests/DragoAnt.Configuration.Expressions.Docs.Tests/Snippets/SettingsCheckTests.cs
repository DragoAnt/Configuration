namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class SettingsCheckTests
{
    [Fact]
    public void Functions_of_all_packages_are_known() => FindProblems("""
        {
          // A comment and a comma at the end are allowed.
          "A": "~{branch}~{env(X) ?? ~{user}}~{1pass(op://dev/retail/password) | conn}~{config(B)}~{var(C)}",
          "B": "~{aws-secret(contoso/db, password)}~{azure-secret(contoso-dev, db-password)}~{{x}",
        }
        """).Should().BeEmpty();

    [Fact]
    public void A_function_schema_or_format_of_the_code_in_the_page_is_known() => FindProblems(
        """{ "A": "~{stand}~{co:stand | xml}" }""",
        """o.AddFunc("stand", _ => "").AddFormat("xml", x => x).WithSchema("co", x => x);""").Should().BeEmpty();

    [Theory]
    [InlineData("~{stand}", "no package has the function 'stand'")]
    [InlineData("~{env(~{stand})}", "no package has the function 'stand'")]
    [InlineData("~{env(X) ?? ~{stand}}", "no package has the function 'stand'")]
    [InlineData("~{branch | xml}", "the package has no format 'xml'")]
    [InlineData("~{branch | lower | xml}", "the package has no format 'xml'")]
    [InlineData("~{vault(app/db)}", "the function 'vault' takes 2 arguments, not 1.")]
    [InlineData("~{branch", "the expression is wrong at position 0.")]
    public void A_wrong_expression_is_a_problem_at_its_line(string text, string problem) =>
        FindProblems($$"""
            {
              "A": "x",
              "B": "{{text}}"
            }
            """).Should().ContainSingle().Which.Should().StartWith($"docs/a.md:4: {problem}");

    [Theory]
    [InlineData("\"A\": \"x\"")]
    [InlineData("{ \"A\": ")]
    [InlineData("")]
    public void A_block_that_is_not_json_is_a_problem(string json) =>
        FindProblems(json).Should().ContainSingle().Which.Should().StartWith("docs/a.md:2: the jsonc block is not valid");

    private static IEnumerable<string> FindProblems(string json, string code = "") => SettingsCheck.FindProblems(
        MarkdownPage.Parse("docs/a.md", $"```jsonc\n{json.ReplaceLineEndings("\n")}\n```\n\n```csharp\n{code}\n```"));
}
