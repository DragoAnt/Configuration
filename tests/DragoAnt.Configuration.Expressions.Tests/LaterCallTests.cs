using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>AddExpressions without a mode adds to an earlier call.</summary>
public sealed class LaterCallTests
{
    [Theory]
    [InlineData(true, ExpressionMode.Expand)]
    [InlineData(true, ExpressionMode.Reject)]
    [InlineData(false, ExpressionMode.Expand)]
    [InlineData(false, ExpressionMode.Reject)]
    public void It_keeps_the_mode_and_the_settings_and_reads_the_sources_in_between(bool hasManager, ExpressionMode mode)
    {
        IConfigurationBuilder builder = hasManager ? new ConfigurationManager() : new ConfigurationBuilder();
        builder.AddExpressions(mode, o =>
        {
            o.AddFunc("stand", _ => "abc-50").MustBeLast = true;
            o.ContentRoot = "root";
        });
        builder.AddInMemoryCollection([new("Db", "~{stand}")]);

        builder.AddExpressions(o => o.AddFunc("next", _ => "n")).Should().BeSameAs(builder);

        var root = builder.Build();
        if (mode == ExpressionMode.Expand)
            root["Db"].Should().Be("abc-50");
        else
            root.Invoking(it => it["Db"]).Should().Throw<ExpressionException>().Which.Code.Should().Be("not-local");
        var options = builder.Sources.OfType<ExpressionConfigurationSource>().Distinct().Single().Options;
        options.MustBeLast.Should().BeTrue();
        options.ContentRoot.Should().Be("root");
        options.Registry.TryGet("next", out _).Should().BeTrue();
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public void It_keeps_the_environment_of_a_host(string environment, bool isReplaced)
    {
        var builder = CreateHost(environment);

        builder.Configuration.AddExpressions(_ => { });

        if (isReplaced)
            builder.Configuration["Db"].Should().Be("abc-50");
        else
            Fail(() => builder.Configuration["Db"]).Message.Should().Contain("in the environment 'Production'");
    }

    [Fact]
    public void It_can_still_change_where_expressions_are_replaced()
    {
        var builder = CreateHost("Test");
        builder.Configuration.AddExpressions(_ => { });
        Fail(() => builder.Configuration["Db"]).Code.Should().Be("not-local");

        builder.Configuration.AddExpressions(o => o.LocalEnvironments.Add("Test"));

        builder.Configuration["Db"].Should().Be("abc-50");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_an_earlier_call_it_is_an_error_and_changes_nothing(bool hasManager)
    {
        IConfigurationBuilder builder = hasManager ? new ConfigurationManager() : new ConfigurationBuilder();
        var count = builder.Sources.Count;

        var error = Fail(() => builder.AddExpressions(_ => { }));

        error.Code.Should().Be("expressions-missing");
        error.Message.Should().Contain("there is none").And.Contain("Fix: call AddConfigurationExpressions").And.Contain("ExpressionMode.Expand");
        builder.Sources.Should().HaveCount(count);
    }

    [Fact]
    public void A_call_that_throws_keeps_the_mode()
    {
        var manager = new ConfigurationManager();
        manager.AddInMemoryCollection([new("Db", "~{stand}")]);
        manager.AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"));

        manager.Invoking(it => it.AddExpressions(_ => throw new TimeoutException())).Should().Throw<TimeoutException>();

        manager["Db"].Should().Be("abc-50");
    }

    [Fact]
    public void The_arguments_are_checked()
    {
        var noBuilder = () => ExpressionConfigurationExtensions.AddExpressions(null!, _ => { });
        var noOptions = () => new ConfigurationBuilder().AddExpressions(null!);

        noBuilder.Should().Throw<ArgumentNullException>().WithParameterName("builder");
        noOptions.Should().Throw<ArgumentNullException>().WithParameterName("configure");
    }

    [Theory]
    [InlineData("later-source")]
    [InlineData("must-be-last")]
    [InlineData("source-inserted")]
    public void The_fix_of_an_error_about_the_order_names_this_call(string code)
    {
        var builder = new ConfigurationBuilder();
        builder.AddExpressions(ExpressionMode.Expand, o => o.MustBeLast = code == "must-be-last");
        var later = new TestSource("Db", "~{stand}");
        if (code == "source-inserted")
            builder.Sources.Insert(0, later);
        else
            builder.Add(later);

        var error = Fail(() =>
        {
            builder.Build().VerifyExpressions();
            return null;
        });

        error.Code.Should().Be(code);
        error.Message.Should().Contain("AddExpressions(_ => { }) on the configuration builder");
    }

    private static ExpressionException Fail(Func<object?> act) => act.Should().Throw<ExpressionException>().Which;

    private static HostApplicationBuilder CreateHost(string environment)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new() { EnvironmentName = environment });
        builder.AddConfigurationExpressions(o => o.AddFunc("stand", _ => "abc-50"));
        builder.Configuration.AddInMemoryCollection([new("Db", "~{stand}")]);
        return builder;
    }
}
