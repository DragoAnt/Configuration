using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The same values and the same errors on a computer with another language.</summary>
public sealed class OddCultureTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public OddCultureTests()
    {
        var git = Directory.CreateDirectory(Path.Combine(_temp.Path, ".git")).FullName;
        File.WriteAllText(Path.Combine(git, "HEAD"), "ref: refs/heads/feature/INFO-50-title\n");
    }

    /// <summary>Decimal comma, the Turkish i, the minus U+2212, other digits and calendars.</summary>
    public static TheoryData<string> Cultures => ["de-DE", "tr-TR", "az-Latn-AZ", "sv-SE", "ar-SA", "fa-IR", "th-TH", "zh-CN"];

    public void Dispose() => _temp.Dispose();

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Values_do_not_depend_on_the_culture(string culture)
    {
        var values = In(culture, () =>
        {
            var root = Build(
                ("Port", "~{port(5000)}"),
                ("Ticket", "~{ticket | lower}"),
                ("Upper", "~{branch | upper}"),
                ("Slug", "~{branch | slug}"),
                ("Variable", "~{var(TITLE)}"),
                ("Config", "~{config(MAIN:TITLE)}"),
                ("Main:Title", "i"),
                ("ConfigurationExpressions:Vars:title", "ab;ı"));
            root.VerifyExpressions();
            return new[] { "Port", "Ticket", "Upper", "Slug", "Variable", "Config" }.Select(key => root[key]).ToList();
        });

        values.Should().Equal("5000", "info-50", "FEATURE/INFO-50-TITLE", "feature-info-50-title", "ab;ı", "i");
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void Errors_do_not_depend_on_the_culture(string culture)
    {
        var expected = In("", Mistakes);

        In(culture, Mistakes).Should().Equal(expected);
        expected.Should().HaveCount(7).And.ContainSingle(message => message.Contains("Did you mean TITLE?")).And
            .ContainSingle(message => message.Contains("took longer than 0.05 s"));
    }

    private static T In<T>(string culture, Func<T> read)
    {
        var (before, beforeUi) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            return read();
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (before, beforeUi);
        }
    }

    private List<string> Mistakes() => [.. Build(
            ("Near", "~{var(TITEL)}"),
            ("Unknown", "~{INFO}"),
            ("Argument", "~{port(five)}"),
            ("Large", "~{port(65536)}"),
            ("Slow", "~{slow}"),
            ("Count", "~{port(1, 2)}"),
            ("Unused", "~{var(TITLE)}"),
            ("ConfigurationExpressions:Vars:TITLE", "a"),
            ("ConfigurationExpressions:Vars:İI", "a"))
        .FindExpressionMistakes().Select(mistake => mistake.Message)];

    private IConfigurationRoot Build(params (string Key, string Value)[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
        .AddExpressions(ExpressionMode.Expand, o =>
        {
            o.ContentRoot = _temp.Path;
            o.AddExtension<GitExtension>(git => git.TicketProjects = ["info"]);
            o.AddExtension<SlowExtension>(slow => slow.FunctionTimeout = TimeSpan.FromMilliseconds(50));
        })
        .Build();

    private sealed class SlowExtension : ExpressionExtension<ExpressionContext>
    {
        protected override ExpressionContext CreateContext(ExpressionContext context) => context;

        protected internal override void AddBuiltIns() => AddFunc("slow", ctx =>
        {
            ctx.CancellationToken.WaitHandle.WaitOne();
            return "";
        });
    }
}
