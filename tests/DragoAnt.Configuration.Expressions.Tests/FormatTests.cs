using System.Data.Common;
using System.Globalization;
using System.Text.Json;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class FormatTests
{
    public static TheoryData<string> Values =>
    [
        "simple1",
        "ab;cd",
        "ab;Encrypt=False",
        "\"start",
        "it's;x",
        "x'y\"z;",
        " lead",
        "p@ss/w#1",
    ];

    [Theory]
    [MemberData(nameof(Values))]
    public void Conn_keeps_the_value_and_the_other_parts(string value)
    {
        var text = $"Server=db;Password={Format("conn", value)};Database=retail";

        var parsed = new DbConnectionStringBuilder { ConnectionString = text };

        parsed.Count.Should().Be(3);
        parsed["Server"].Should().Be("db");
        parsed["Password"].Should().Be(value);
        parsed["Database"].Should().Be("retail");
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Json_keeps_the_value_and_the_other_parts(string value)
    {
        var text = $$"""{"user":"app","pwd":"{{Format("json", value)}}","db":"retail"}""";

        using var parsed = JsonDocument.Parse(text);

        parsed.RootElement.EnumerateObject().Select(property => (property.Name, property.Value.GetString()))
            .Should().Equal(("user", "app"), ("pwd", value), ("db", "retail"));
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Url_keeps_the_value_and_the_other_parts(string value)
    {
        var text = $"amqp://app:{Format("url", value)}@mq:5672/retail";

        var parsed = new Uri(text);

        var user = parsed.UserInfo.Split(':');
        user.Should().HaveCount(2);
        user[0].Should().Be("app");
        Uri.UnescapeDataString(user[1]).Should().Be(value);
        parsed.Host.Should().Be("mq");
        parsed.Port.Should().Be(5672);
        parsed.AbsolutePath.Should().Be("/retail");
    }

    [Fact]
    public void Json_leaves_readable_characters_as_they_are() =>
        Format("json", "a+b<c>é").Should().Be("a+b<c>é");

    [Fact]
    public void Lower_and_upper_do_not_depend_on_the_culture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
        try
        {
            Format("lower", "INT-50 Ü").Should().Be("int-50 ü");
            Format("upper", "int-50 ü").Should().Be("INT-50 Ü");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("feature/ABC-50 New API", "feature-abc-50-new-api")]
    [InlineData("abc", "abc")]
    [InlineData("50", "50")]
    [InlineData("--a__b..c//", "a-b-c")]
    [InlineData("Café Ü1", "caf-1")]
    [InlineData("a😀b", "a-b")]
    [InlineData("\u212A\u0130x", "x")]
    [InlineData("\u0663x", "x")]
    [InlineData("a\r\n\tb", "a-b")]
    public void Slug_keeps_ascii_letters_and_digits(string value, string expected) =>
        Format("slug", value).Should().Be(expected);

    [Fact]
    public void Slug_has_at_most_63_characters()
    {
        var start = new string('a', 62);

        Format("slug", start + "bc").Should().Be(start + "b");
        Format("slug", start + "/c").Should().Be(start, "a cut leaves no '-' at the end");
        Format("slug", new string('/', 100) + start).Should().Be(start);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("/-_.")]
    [InlineData("éü")]
    public void Slug_without_a_letter_or_digit_is_an_error(string value) => ShouldFail("slug", value);

    [Theory]
    [InlineData("", "")]
    [InlineData("hunter2", "aHVudGVyMg==")]
    [InlineData("é😀", "w6nwn5iA")]
    [InlineData(" ;\n", "IDsK")]
    [InlineData("\uFEFFa", "77u/YQ==")]
    public void Base64_and_unbase64_are_the_reverse_of_each_other(string value, string encoded)
    {
        Format("base64", value).Should().Be(encoded);
        Format("unbase64", encoded).Should().Be(value);
    }

    [Fact]
    public void Base64_of_half_a_character_is_an_error() => ShouldFail("base64", "a\uD83D");

    [Fact]
    public void Unbase64_ignores_line_breaks() => Format("unbase64", "aHVu\r\ndGVyMg==\n").Should().Be("hunter2");

    [Theory]
    [InlineData("hunter2")]
    [InlineData("aHVudGVyMg")]
    [InlineData("77-_")]
    [InlineData("é")]
    [InlineData("/w==")]
    [InlineData("7aCA")]
    public void Unbase64_of_a_wrong_text_is_an_error(string value) => ShouldFail("unbase64", value);

    [Theory]
    [InlineData("", "")]
    [InlineData(" \t\r\n\u00A0\u3000", "")]
    [InlineData(" a b\n", "a b")]
    [InlineData("\u2003é\u2003", "é")]
    [InlineData("--", "--")]
    public void Trim_removes_white_space_at_both_ends(string value, string expected) =>
        Format("trim", value).Should().Be(expected);

    private static void ShouldFail(string name, string value)
    {
        var format = () => Format(name, value);

        var error = format.Should().Throw<ExpressionException>().Which;
        error.Message.Should().Contain("Fix: ").And.EndWith("#format-failed");
        error.InnerException.Should().BeNull();
    }

    private static string Format(string name, string value)
    {
        new ExpressionOptions().Registry.TryGetFormat(name, out var format).Should().BeTrue(name);
        return format!(value);
    }
}
