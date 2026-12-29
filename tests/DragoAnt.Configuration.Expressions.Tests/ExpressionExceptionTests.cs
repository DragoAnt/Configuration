namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class ExpressionExceptionTests
{
    [Fact]
    public void Carries_the_keys() => new ExpressionException("text", "A:B").Keys.Should().Equal("A:B");
}
