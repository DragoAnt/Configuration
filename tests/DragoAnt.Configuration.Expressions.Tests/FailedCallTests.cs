using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A second call that throws leaves the settings of the extensions as they were.</summary>
public sealed class FailedCallTests
{
    private readonly ConfigurationManager _manager = new();

    [Fact]
    public void The_settings_of_a_package_extension_come_back()
    {
        Add(o => o.AddExtension<GitExtension>(git => (git.TicketStyles, git.TicketProjects) = (TicketStyle.Number, ["ABC"])));
        var git = Find<GitExtension>();

        FailAfter(o => o.AddExtension<GitExtension>(changed =>
        {
            changed.TicketStyles = TicketStyle.Scope;
            changed.TicketProjects = ["OPS"];
            changed.TicketPattern = "(?<ticket>x)";
            changed.TicketFromCommit = true;
            changed.FunctionTimeout = TimeSpan.FromSeconds(1);
            changed.FallbackOnFailure = true;
        }));

        git.TicketStyles.Should().Be(TicketStyle.Number);
        git.TicketProjects.Should().Equal("ABC");
        git.TicketPattern.Should().BeNull();
        git.TicketFromCommit.Should().BeFalse();
        git.FunctionTimeout.Should().BeNull();
        git.FallbackOnFailure.Should().BeFalse();
    }

    [Fact]
    public void The_settings_of_an_own_extension_come_back_in_each_schema()
    {
        Add(o => o.AddExtension<StandExtension>(x => x.Name = "first").WithSchema("co", x => x.AddExtension<StandExtension>()));

        FailAfter(o => o
            .AddExtension<StandExtension>(x => x.Name = "second")
            .WithSchema("co", x => x.AddExtension<StandExtension>(stand => stand.Name = "second")));

        Find<StandExtension>().Name.Should().Be("first");
        Find<StandExtension>("co").Name.Should().BeNull();
    }

    [Fact]
    public void A_setting_that_cannot_be_read_or_set_does_not_replace_the_error()
    {
        Add(o => o.AddExtension<StandExtension>(x => x.Limit = 1));

        FailAfter(o => o.AddExtension<StandExtension>(x => (x.Limit, x.Name) = (2, "second")));

        Find<StandExtension>().Name.Should().BeNull("the other settings still come back");
    }

    private void Add(Action<ExpressionOptions> configure) => _manager.AddExpressions(ExpressionMode.Expand, configure);

    private void FailAfter(Action<ExpressionOptions> configure)
    {
        var add = () => Add(o =>
        {
            configure(o);
            throw new TimeoutException();
        });

        add.Should().Throw<TimeoutException>();
    }

    private T Find<T>(string? schema = null)
        where T : ExpressionExtension => _manager.Sources.OfType<ExpressionConfigurationSource>().Single().Options.Registry
        .FindExtension(typeof(T), schema).Should().BeOfType<T>().Which;

    private sealed class StandExtension : ExpressionExtension<ExpressionContext>
    {
        private int _limit;

        public string? Name { get; set; }

        /// <summary>A limit that can only grow, as a setting of a user could do it.</summary>
        public int Limit
        {
            get => _limit;
            set => _limit = value > _limit ? value : throw new InvalidOperationException();
        }

        public string Broken
        {
            get => throw new InvalidOperationException();
            set => throw new InvalidOperationException(value);
        }

        protected override ExpressionContext CreateContext(ExpressionContext context) => context;

        protected internal override void AddBuiltIns() => AddFunc("stand", _ => Name);
    }
}
