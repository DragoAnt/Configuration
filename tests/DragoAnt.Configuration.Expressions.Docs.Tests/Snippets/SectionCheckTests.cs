namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class SectionCheckTests
{
    [Theory]
    [InlineData("""{ "Vars": { "Domain": "x" } }""")]
    [InlineData("""{ "Vars:Domain": "x" }""")]
    [InlineData("""{ "Presets": { "stage": {} } }""")]
    [InlineData("""{ "ConfigurationExpressions": { "Presets": { "stage": { "Vars": { "Domain": "x" } } } } }""")]
    [InlineData("""{ "environmentVariables": { "Preset": "stage" } }""")]
    public void A_setting_at_the_root_of_json_is_a_problem(string json) =>
        Check($"# A\n\n```jsonc\n{json}\n```\n").Should().NotBeEmpty().And.OnlyContain(problem => problem.StartsWith("docs/a.md:4: "));

    [Theory]
    [InlineData("""{ "ConfigurationExpressions": { "Vars": { "Domain": "x" }, "Preset": "stage", "GitBranch": "main" } }""")]
    [InlineData("""{ "ConfigurationExpressions:Vars:Domain": "x", "ContosoExpressions": { "Vars": {} } }""")]
    [InlineData("""{ "ConfigurationExpressions": { "Presets": { "stage": { "ConfigurationExpressions": { "Vars": {} } } } } }""")]
    [InlineData("""{ "environmentVariables": { "ConfigurationExpressions__Preset": "stage" } }""")]
    public void A_setting_in_the_section_is_correct(string json) =>
        Check($"# A\n\n```jsonc\n{json}\n```\n").Should().BeEmpty();

    [Theory]
    [InlineData("`~{config(Vars:Domain)}`")]
    [InlineData("new(\"Vars:Domain\", \"x\")")]
    [InlineData("new(\"ConfigurationExpressions:Presets:stage:Vars:Domain\", \"x\")")]
    [InlineData("`o.UsePresets(\"Preset\")`")]
    [InlineData("the section `Vars`")]
    [InlineData("`--Preset stage`")]
    [InlineData("-e DA_EXPRESSIONS_GIT_BRANCH=main")]
    public void A_root_name_in_the_text_is_a_problem(string text) =>
        Check($"# A\n\n{text}\n").Should().ContainSingle().Which.Should().StartWith("docs/a.md:3: ");

    [Theory]
    [InlineData("`~{config(ConfigurationExpressions:Vars:Domain)}` and `ConfigurationExpressions__GitBranch`")]
    [InlineData("`ConfigurationExpressions:Presets:stage:ConfigurationExpressions:Vars:Domain`")]
    [InlineData("`Preset: there is no preset 'stgae'. Presets: feature, stage.`")]
    [InlineData("# Presets")]
    public void Other_text_is_correct(string text) => Check($"# A\n\n{text}\n").Should().BeEmpty();

    private static IEnumerable<string> Check(string text) => SectionCheck.FindProblems(MarkdownPage.Parse("docs/a.md", text));
}
