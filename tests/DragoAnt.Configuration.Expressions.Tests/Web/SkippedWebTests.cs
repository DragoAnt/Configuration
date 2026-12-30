namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Shows in the report of net48 which tests run only in the other targets.</summary>
public sealed class SkippedWebTests
{
    private const string Reason = "TestWeb needs ASP.NET Core 9 or later, which .NET Framework does not have.";

    [Fact(Skip = Reason)]
    public void The_tests_of_WebApplicationTests()
    {
    }

    [Fact(Skip = Reason)]
    public void The_tests_of_WebFactoryTests()
    {
    }
}
