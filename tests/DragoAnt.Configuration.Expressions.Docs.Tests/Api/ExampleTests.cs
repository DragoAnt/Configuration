using System.Xml.Linq;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class ExampleTests
{
    private static readonly List<(string Name, string Code)> InDocComments =
    [
        .. from assembly in Assemblies.Packages
           from member in XDocument.Load(Path.ChangeExtension(assembly.Location, ".xml")).Descendants("member")
           from code in member.Elements("example").Elements("code")
           select (member.Attribute("name")!.Value, code.Value.Trim()),
    ];

    [Fact]
    public void Every_example_of_a_doc_comment_compiles()
    {
        var examples = InDocComments.Where(example => !IsSetting(example.Code)).ToList();

        examples.Should().NotBeEmpty();
        string.Join('\n', ExampleCheck.FindProblems(examples)).Should().BeEmpty();
    }

    [Fact]
    public void Every_setting_in_a_doc_comment_is_valid_and_its_functions_exist()
    {
        var pages = InDocComments.Where(example => IsSetting(example.Code))
            .Select(example => MarkdownPage.Parse(example.Name, $"```jsonc\n{{ {example.Code} }}\n```")).ToList();

        pages.Should().NotBeEmpty();
        string.Join('\n', pages.SelectMany(SettingsCheck.FindProblems)).Should().BeEmpty();
    }

    [Fact]
    public void Every_line_of_options_in_a_page_compiles()
    {
        var examples = Repository.Pages.SelectMany(page => page.Blocks)
            .Where(block => block.Language == "text" && block.Text.StartsWith("o.", StringComparison.Ordinal))
            .Select(block => ($"{block.Page}:{block.Line}", block.Text)).ToList();

        examples.Should().NotBeEmpty();
        string.Join('\n', ExampleCheck.FindProblems(examples)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("o.AddFnc(\"stand\", ctx => \"abc-50\")", "CS1061")]
    [InlineData("o.AddFormat(\"xml\", value => null)", "CS8603")]
    [InlineData("protected override string Name => \"\";", "CS0115")]
    [InlineData("public sealed class ContosoContext : ExpressionContext;", "CS7036")]
    public void An_example_that_does_not_compile_is_a_problem_with_its_name(string code, string error) =>
        ExampleCheck.FindProblems([("M:Contoso", code)]).Should().ContainSingle().Which.Should().StartWith($"M:Contoso: {error}");

    private static bool IsSetting(string code) => code.StartsWith('"');
}
