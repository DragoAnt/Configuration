using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class MustBeLastTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly RecordingLoggerProvider _log = new();
    private readonly ConfigurationBuilder _builder = new();
    private readonly ConfigurationManager _manager = new();

    public void Dispose()
    {
        _temp.Dispose();
        _manager.Dispose();
    }

    [Fact]
    public void It_is_off_by_default()
    {
        new ExpressionOptions().MustBeLast.Should().BeFalse();
        Add(_builder, o => o.MustBeLast = false);

        AddPlainFile(_builder, "a.json").Build()["Db"].Should().Be("abc-50");
    }

    [Fact]
    public void Nothing_later_is_no_error()
    {
        Add(_builder);
        Add(_manager);

        _builder.Build()["Db"].Should().Be("abc-50");
        _manager["Db"].Should().Be("abc-50");
        _manager.VerifyExpressions();
        _log.Entries.Should().NotContain(entry => entry.Id == 5);
    }

    [Fact]
    public void A_builder_names_every_later_source_at_build()
    {
        Add(_builder);
        AddPlainFile(_builder, "a.json").AddInMemoryCollection([new("C", "x")]);

        var build = () => _builder.Build();

        ShouldNameBoth(build.Should().Throw<ExpressionException>().Which);
    }

    [Fact]
    public void A_later_source_that_cannot_be_built_has_the_name_of_its_type()
    {
        Add(_builder);
        _builder.Add(new BrokenSource());

        var build = () => _builder.Build();

        build.Should().Throw<ExpressionException>().Which.Message.Should().Contain(nameof(BrokenSource));
    }

    [Fact]
    public void A_manager_names_every_later_source_at_the_next_read()
    {
        Add(_manager);
        _manager["Db"].Should().Be("abc-50");
        AddPlainFile(_manager, "a.json").AddInMemoryCollection([new("C", "x")]);

        var read = () => _manager["Db"];

        ShouldNameBoth(read.Should().Throw<ExpressionException>().Which);
        read.Should().Throw<ExpressionException>("the error stays");
        _log.Entries.Should().ContainSingle(entry => entry.Id == 5);
    }

    [Fact]
    public void A_manager_names_every_later_source_in_the_check()
    {
        Add(_manager);
        AddPlainFile(_manager, "a.json").AddInMemoryCollection([new("C", "x"), new("Db", "x")]);

        var verify = () => _manager.VerifyExpressions();

        ShouldNameBoth(verify.Should().Throw<ExpressionException>().Which);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_second_call_makes_it_right(bool hasManager)
    {
        IConfigurationBuilder builder = hasManager ? _manager : _builder;
        Add(builder);
        AddPlainFile(builder, "a.json");

        builder.AddExpressions(ExpressionMode.Expand, o => o.ContentRoot = (builder as IConfiguration)?["Db"]);

        var root = builder.Build();
        root["Db"].Should().Be("abc-50");
        root["Plain"].Should().Be("x");
        root.VerifyExpressions();
        SourceOf(builder).Options.MustBeLast.Should().BeTrue();
        _log.Entries.Should().NotContain(entry => entry.Id == 5);
    }

    [Fact]
    public void A_second_call_that_fails_does_not_change_it()
    {
        Add(_manager);

        var add = () => _manager.AddExpressions(ExpressionMode.Expand, o =>
        {
            o.MustBeLast = false;
            throw new TimeoutException();
        });

        add.Should().Throw<TimeoutException>();
        SourceOf(_manager).Options.MustBeLast.Should().BeTrue();
    }

    [Fact]
    public void A_read_inside_of_a_function_writes_its_line_after_the_function()
    {
        var isInside = false;
        var wasInside = false;
        _log.OnEntry = _ => wasInside |= isInside;
        Add(_manager);
        _manager.AddInMemoryCollection([new("C", "x")]);
        var outer = new ConfigurationBuilder().AddInMemoryCollection([new("A", "~{inner}")])
            .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("inner", _ =>
            {
                isInside = true;
                try
                {
                    return _manager["Db"];
                }
                catch (ExpressionException)
                {
                    return "wrong order";
                }
                finally
                {
                    isInside = false;
                }
            }))
            .Build();

        outer["A"].Should().Be("wrong order");

        _log.Entries.Should().ContainSingle(entry => entry.Id == 5);
        wasInside.Should().BeFalse();
    }

    private void Add(IConfigurationBuilder builder, Action<ExpressionOptions>? more = null) => builder
        .AddInMemoryCollection([new("Db", "~{stand}")])
        .AddExpressions(ExpressionMode.Expand, o =>
        {
            o.AddFunc("stand", _ => "abc-50");
            o.LoggerFactory = _log.CreateFactory();
            o.MustBeLast = true;
            more?.Invoke(o);
        });

    private IConfigurationBuilder AddPlainFile(IConfigurationBuilder builder, string name)
    {
        var file = Path.Combine(_temp.Path, name);
        File.WriteAllText(file, """{"Plain":"x"}""");
        return builder.AddJsonFile(file);
    }

    private void ShouldNameBoth(ExpressionException error)
    {
        error.Keys.Should().BeEmpty();
        error.Message.Should()
            .StartWith("These sources were added after the expressions: JsonConfigurationProvider for 'a.json'").And
            .Contain("; MemoryConfigurationProvider. With MustBeLast this is an error.").And
            .Contain("Fix: move the call to the end").And
            .EndWith("#must-be-last");
        _log.Entries.Should().ContainSingle(entry => entry.Id == 5).Which.Should().Match<LogEntry>(entry =>
            entry.Level == LogLevel.Error
            && entry.Text.Contains("a.json")
            && entry.Text.Contains("MemoryConfigurationProvider")
            && entry.Text.Contains("ove the call to the end"));
    }

    private static ExpressionConfigurationSource SourceOf(IConfigurationBuilder builder) =>
        builder.Sources.OfType<ExpressionConfigurationSource>().First();

    private sealed class BrokenSource : IConfigurationSource
    {
        public IConfigurationProvider Build(IConfigurationBuilder builder) => throw new InvalidDataException();
    }
}
