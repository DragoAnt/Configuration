using System.Globalization;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitPortTests : IDisposable
{
    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    // The numbers are 1 + 0xF6AD30E6 % 500 and 1 + 0x1778C2D9 % 500, the start of the SHA-256 of the names.
    [Theory]
    [InlineData("abc-50", 383)]
    [InlineData("retail", 170)]
    public void A_worktree_has_its_own_ports(string name, int number)
    {
        _git.InitWithCommit();
        var values = _git.Open(_git.AddWorktree(name, "one"));
        var port = 5000 + (10 * number);

        values.Read("~{port(5000)}").Should().Be(port.ToString(CultureInfo.InvariantCulture));
        values.Read("~{port(5001)}").Should().Be((port + 1).ToString(CultureInfo.InvariantCulture));
        values.Log.Should().HaveCount(2).And.Contain(entry => entry.Contains($"~{{port(5000)}} = {port} "));
    }

    [Fact]
    public void The_base_stays_in_the_main_checkout_and_without_a_repository()
    {
        _git.Open(_git.Init()).Read("~{port(5000)}").Should().Be("5000");
        _git.Open(_git.AddFolder("app")).Read("~{port(5000)}").Should().Be("5000");
    }

    [Theory]
    [InlineData("hunter2")]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData(" 5000")]
    [InlineData("5,000")]
    [InlineData("99999999999")]
    public void A_base_that_is_not_a_number_is_an_error(string text) =>
        _git.Open(_git.AddFolder("app")).Fail($"~{{port('{text}') ?? 1}}").Should().Contain("the base is not a port number");

    [Fact]
    public void A_port_above_the_largest_one_is_an_error()
    {
        var main = _git.InitWithCommit();
        var worktree = _git.AddWorktree("abc-50", "one");

        _git.Open(main).Read("~{port(65535)}").Should().Be("65535");
        _git.Open(main).Fail("~{port(65536) ?? 1}").Should().Contain("above 65535").And.Contain("60535");
        _git.Open(worktree).Fail("~{port(65535) ?? 1}").Should().Contain("above 65535");
        _git.Open(worktree).Fail("~{port(2147483647) ?? 1}").Should().Contain("above 65535");
    }
}
