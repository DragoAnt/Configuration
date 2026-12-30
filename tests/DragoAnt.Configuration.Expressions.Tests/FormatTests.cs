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

    private static string Format(string name, string value)
    {
        new ExpressionOptions().Registry.TryGetFormat(name, out var format).Should().BeTrue(name);
        return format!(value);
    }
}
