namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class MarkdownPageTests
{
    [Fact]
    public void A_block_has_its_language_text_and_line()
    {
        var page = Parse("""
            # Title

            ```csharp
            var a = 1;

            var b = 2;
            ```

            ```text
            x
            ```
            """);

        page.Blocks.Should().Equal(
            new CodeBlock("docs/a.md", 4, "csharp", "var a = 1;\n\nvar b = 2;", null),
            new CodeBlock("docs/a.md", 10, "text", "x", null));
    }

    [Fact]
    public void A_block_in_a_list_loses_only_the_indent_of_the_list()
    {
        var page = Parse("""
            1. Step:

               ```csharp
               if (true)
                   Run();
               ```
            """);

        page.Blocks.Should().ContainSingle().Which.Text.Should().Be("if (true)\n    Run();");
    }

    [Fact]
    public void A_longer_fence_can_hold_a_shorter_one()
    {
        var page = Parse("````text\n```csharp\nx\n```\n````");

        page.Blocks.Should().ContainSingle().Which.Text.Should().Be("```csharp\nx\n```");
    }

    [Theory]
    [InlineData("<!-- no-run: needs an account -->\n", "needs an account")]
    [InlineData("<!-- no-run: needs an account -->\n\n", "needs an account")]
    [InlineData("<!-- no-run: -->\n", "")]
    [InlineData("<!-- no-run -->\n", "")]
    [InlineData("<!-- no-run: old -->\ntext\n", null)]
    [InlineData("<!-- other -->\n", null)]
    public void The_comment_above_a_block_has_the_reason(string above, string? reason) =>
        Parse($"{above}```csharp\nx\n```").Blocks.Should().ContainSingle().Which.NoRunReason.Should().Be(reason);

    [Fact]
    public void Links_are_found_outside_of_code()
    {
        var page = Parse("""
            [![CI](badge.svg)](https://contoso.com/ci) and [a](./b.md#c "title")
            `[no](code.md)` <a href="d.md">d</a>

            ```text
            [no](block.md)
            ```
            [e]: f.md
            """);

        page.Links.Should().Equal(
            new PageLink(1, "badge.svg"),
            new PageLink(1, "https://contoso.com/ci"),
            new PageLink(1, "./b.md#c"),
            new PageLink(2, "d.md"),
            new PageLink(7, "f.md"));
    }

    // The expected anchors are the ones of the toc extension of Python-Markdown.
    [Theory]
    [InlineData("# No value", "no-value")]
    [InlineData("## `aws-secret`", "aws-secret")]
    [InlineData("## Fallbacks ##", "fallbacks")]
    [InlineData("## What you can't do: a list", "what-you-cant-do-a-list")]
    [InlineData("## Build - and test", "build-and-test")]
    [InlineData("## The `a_b` name", "the-a_b-name")]
    [InlineData("## A [link](x.md) and **bold** _text_", "a-link-and-bold-text")]
    [InlineData("## Café", "cafe")]
    [InlineData("## Use `~{file(<path>)}`", "use-filepath")]
    public void A_heading_has_the_anchor_of_the_site(string heading, string anchor) =>
        Parse(heading).Anchors.Should().Equal(anchor);

    [Fact]
    public void The_same_heading_again_gets_a_number() =>
        Parse("## A\n## A\n## A\n## ?\n").Anchors.Should().Equal("a", "a_1", "a_2", "_1");

    [Fact]
    public void A_comment_in_code_is_no_heading() =>
        Parse("```sh\n# Install\n```\n#no\n").Anchors.Should().BeEmpty();

    private static MarkdownPage Parse(string text) => MarkdownPage.Parse("docs/a.md", text.ReplaceLineEndings("\n"));
}
