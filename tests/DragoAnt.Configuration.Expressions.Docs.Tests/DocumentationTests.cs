namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>The checks on the README, the package readmes, the documentation and the skill.</summary>
public sealed class DocumentationTests(SnippetRunner runner)
{
    // Only the changelog may name it: a user searches there for the variable that is not read any more.
    private const string OldBranchVariable = "`DA_EXPRESSIONS_GIT_BRANCH`";

    private static readonly string[] OtherNamesOfCSharp = ["cs", "c#", "C#", "CSharp"];

    [Fact]
    public void The_readmes_and_the_skill_are_found() => Repository.Pages.Select(page => page.Path).Should()
        .Contain(["README.md", "src/DragoAnt.Configuration.Expressions/package.readme.md", $"{Repository.SkillFolder}/SKILL.md"]);

    [Fact]
    public async Task Every_csharp_block_compiles_and_prints_what_the_page_says()
    {
        var problems = await runner.FindProblems(
            BlocksWith("csharp"),
            SnippetRunner.Limit,
            TestContext.Current.CancellationToken);

        ShouldBeEmpty(problems);
    }

    [Fact]
    public void Every_csharp_block_has_the_name_that_is_checked() =>
        OtherNamesOfCSharp.SelectMany(BlocksWith).Select(block => $"{block.Page}:{block.Line}").Should().BeEmpty();

    [Fact]
    public void No_csharp_block_adds_a_source_after_the_expressions() =>
        ShouldBeEmpty(BlocksWith("csharp").SelectMany(LastCallCheck.FindProblems));

    [Fact]
    public void Every_settings_block_is_valid_and_its_functions_exist() =>
        ShouldBeEmpty(Repository.Pages.SelectMany(SettingsCheck.FindProblems));

    [Fact]
    public void Every_setting_of_the_package_is_shown_in_its_section() =>
        ShouldBeEmpty(Repository.Pages.SelectMany(SectionCheck.FindProblems)
            .Concat(Repository.Sources.Where(file => file.Path != OwnSettingsTests.KeyBuilder)
                .SelectMany(file => SectionCheck.FindProblems(file.Path, file.Text)))
            .Concat(SectionCheck.FindProblems("CHANGELOG.md", Repository.Read("CHANGELOG.md").Replace(OldBranchVariable, ""))));

    [Fact]
    public void Every_relative_link_has_its_file_and_heading() => ShouldBeEmpty(Repository.Pages
        .SelectMany(page => RelativeLinks.FindProblems(Repository.Root, page, Repository.IsReadAlone(page))));

    [Fact]
    public void Every_link_to_the_site_has_its_page_and_heading()
    {
        var links = new SiteLinks(Repository.SitePages);

        ShouldBeEmpty(Repository.Pages.Select(page => (page.Path, page.Text)).Concat(Repository.Sources)
            .SelectMany(file => links.FindProblems(file.Path, file.Text)));
    }

    [Fact]
    public void Every_error_has_a_section_in_the_documentation() =>
        Repository.SitePages["errors.md"].Anchors.Should().Contain(ErrorTexts.Anchors);

    [Fact]
    public void Every_error_has_a_section_in_the_skill() =>
        Repository.Pages.Single(page => page.Path == $"{Repository.SkillFolder}/errors.md").Anchors.Should().Contain(ErrorTexts.Anchors);

    private static IEnumerable<CodeBlock> BlocksWith(string language) =>
        Repository.Pages.SelectMany(page => page.Blocks).Where(block => block.Language == language);

    private static void ShouldBeEmpty(IEnumerable<string> problems) =>
        string.Join("\n\n", problems).Should().BeEmpty();
}
