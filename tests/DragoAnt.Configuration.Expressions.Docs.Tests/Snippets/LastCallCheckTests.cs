namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class LastCallCheckTests
{
    [Theory]
    [InlineData("new ConfigurationBuilder()\n    .AddExpressions(o => { })\n    .AddJsonFile(\"contoso.json\");", "AddJsonFile")]
    [InlineData("new ConfigurationBuilder()\n    .AddExpressions(o => { })\n    .AddUserSecrets<Program>();", "AddUserSecrets")]
    [InlineData("builder.Configuration.AddExpressions(o => { });\n\nbuilder.Configuration.AddEnvironmentVariables();", "AddEnvironmentVariables")]
    [InlineData("builder.AddConfigurationExpressions(o => { });\n\nbuilder.Configuration.Sources.Add(source);", "Add")]
    [InlineData("builder.Configuration.AddExpressions(o => { });\n\nbuilder.Configuration.Add(source);", "Add")]
    public void A_source_after_the_expressions_is_a_problem_at_its_line(string code, string name) =>
        Check(code).Should().ContainSingle().Which.Should().StartWith($"docs/a.md:9: {name} comes after the expressions.");

    [Theory]
    [InlineData("new ConfigurationBuilder().AddJsonFile(\"contoso.json\").AddUserSecrets<Program>().AddExpressions(o => { }).Build();")]
    [InlineData("builder.Configuration.AddJsonFile(\"contoso.json\");\nbuilder.Configuration.AddExpressions(o => o.AddFunc(\"stand\", _ => \"abc-50\"));")]
    [InlineData("builder.Configuration.AddExpressions(o => { });\nbuilder.Services.AddOptions();\nlist.Add(1);")]
    [InlineData("new ConfigurationBuilder().AddJsonFile(\"contoso.json\").Build();")]
    public void Expressions_that_are_last_are_correct(string code) => Check(code).Should().BeEmpty();

    [Fact]
    public void A_second_call_after_the_source_is_correct() =>
        Check("builder.AddExpressions(o => { });\nbuilder.AddJsonFile(\"contoso.json\");\nbuilder.AddExpressions(_ => { });").Should().BeEmpty();

    [Fact]
    public void A_source_that_is_added_later_on_purpose_is_correct() =>
        Check($"builder.AddExpressions(o => {{ }});\n{LastCallCheck.Mark}: a test\nbuilder.AddJsonFile(\"contoso.json\");").Should().BeEmpty();

    private static IEnumerable<string> Check(string code) => LastCallCheck.FindProblems(new("docs/a.md", 7, "csharp", code, null));
}
