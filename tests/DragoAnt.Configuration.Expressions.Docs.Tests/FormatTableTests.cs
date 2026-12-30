namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>The tables of the page about formats say what the formats do.</summary>
public sealed class FormatTableTests
{
    private const string Column = " | ";

    private readonly ExpressionOptions _options = new();
    private readonly string _page = Repository.SitePages["formats.md"].Text;

    [Fact]
    public void The_table_has_every_standard_format() =>
        Rows(columns: 6).Select(row => row[0]).Should().Equal(_options.Registry.FormatNames);

    [Fact]
    public void The_result_of_each_row_is_right()
    {
        foreach (var row in Rows(columns: 6))
            Format(row[0], row[2].Replace('␠', ' ')).Should().Be(row[3], row[0]);
    }

    [Fact]
    public void The_text_about_an_empty_value_is_right()
    {
        foreach (var row in Rows(columns: 6))
        {
            var format = () => Format(row[0], "");
            if (row[5] == "is an error")
                format.Should().Throw<ExpressionException>(row[0]);
            else
                format().Should().Be(row[5] == "stays empty" ? "" : "a text that the test knows", row[0]);
        }
    }

    [Theory]
    [InlineData("o.UseTextFormats = false")]
    [InlineData("o.UseEscapeFormats = false")]
    public void The_table_of_the_switches_names_what_each_one_removes(string line)
    {
        var all = _options.Registry.FormatNames;
        if (line.Contains("Text"))
            _options.UseTextFormats = false;
        else
            _options.UseEscapeFormats = false;

        Rows(columns: 2).Single(row => row[0] == line)[1].Split(", ").Select(name => name.Trim('`'))
            .Should().Equal(all.Except(_options.Registry.FormatNames));
    }

    private IEnumerable<string[]> Rows(int columns) => _page.Split('\n')
        .Where(line => line.StartsWith("| `", StringComparison.Ordinal))
        .Select(line => line.Trim('|', ' ').Split(Column))
        .Where(cells => cells.Length == columns)
        .Select(cells => cells.Select(Unquote).ToArray());

    private static string Unquote(string cell) =>
        cell.Count(character => character == '`') == 2 && cell.StartsWith('`') && cell.EndsWith('`') ? cell[1..^1] : cell;

    private string Format(string name, string value)
    {
        _options.Registry.TryGetFormat(name, out var format).Should().BeTrue(name);
        return format!(value);
    }
}
