namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class LinkTests : IDisposable
{
    private const string Site = SiteLinks.Site;

    private static readonly Dictionary<string, MarkdownPage> Docs = new()
    {
        ["README.md"] = MarkdownPage.Parse("docs/README.md", "# Home"),
        ["functions.md"] = MarkdownPage.Parse("docs/functions.md", "# Functions\n\n## No value"),
        ["concepts/compare.md"] = MarkdownPage.Parse("docs/concepts/compare.md", "# Compare"),
    };

    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("docs-links-");

    public void Dispose() => _temp.Delete(recursive: true);

    [Theory]
    [InlineData("")]
    [InlineData("functions/")]
    [InlineData("functions/#no-value")]
    [InlineData("functions/#")]
    [InlineData("concepts/compare/")]
    public void A_link_to_a_page_and_its_heading_is_correct(string address) =>
        FindSiteProblems($"see {Site}{address}, or \"{Site}{address}\".").Should().BeEmpty();

    [Theory]
    [InlineData("missing/", "the page does not exist.")]
    [InlineData("functions", "the address of a page ends with '/'.")]
    [InlineData("functions/#fail", "docs/functions.md has no heading for this anchor.")]
    public void A_wrong_link_to_the_site_is_a_problem(string address, string problem) =>
        FindSiteProblems($"text\n<see href=\"{Site}{address}\"/>").Should().Equal($"a.cs:2: {Site}{address}: {problem}");

    [Theory]
    [InlineData("other.md")]
    [InlineData("./other.md#a-title")]
    [InlineData("../LICENSE")]
    [InlineData("..")]
    [InlineData("#here")]
    [InlineData("https://contoso.com/x#y")]
    [InlineData("mailto:robin.poe@contoso.com")]
    public void A_relative_link_to_a_file_and_its_heading_is_correct(string link) =>
        FindRelativeProblems(link).Should().BeEmpty();

    [Theory]
    [InlineData("missing.md", "the file does not exist.")]
    [InlineData("other.md#none", "the file has no heading for this anchor.")]
    [InlineData("#none", "the file has no heading for this anchor.")]
    public void A_wrong_relative_link_is_a_problem(string link, string problem) =>
        FindRelativeProblems(link).Should().Equal($"docs/page.md:2: {link}: {problem}");

    [Fact]
    public void A_file_that_is_read_alone_has_only_absolute_links()
    {
        FindRelativeProblems("other.md", isReadAlone: true).Should().ContainSingle().Which.Should().Contain("must be absolute");
        FindRelativeProblems("https://contoso.com", isReadAlone: true).Should().BeEmpty();
    }

    private static IEnumerable<string> FindSiteProblems(string text) => new SiteLinks(Docs).FindProblems("a.cs", text);

    private IEnumerable<string> FindRelativeProblems(string link, bool isReadAlone = false)
    {
        _temp.CreateSubdirectory("docs");
        File.WriteAllText(Path.Combine(_temp.FullName, "LICENSE"), "");
        File.WriteAllText(Path.Combine(_temp.FullName, "docs", "other.md"), "# A title");
        return RelativeLinks.FindProblems(_temp.FullName, MarkdownPage.Parse("docs/page.md", $"# Here\n[a]({link})"), isReadAlone);
    }
}
