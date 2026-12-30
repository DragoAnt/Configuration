namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Shows in the report of net48 and net9.0 which tests run only in the other targets.</summary>
public sealed class SkippedWebTests
{
    private const string Reason = "TestWeb needs ASP.NET Core 10 or 11, so this runs only on net10.0 and net11.0.";

    [Fact(Skip = Reason)]
    public void The_tests_of_WebApplicationTests()
    {
    }

    [Fact(Skip = Reason)]
    public void The_tests_of_WebFactoryTests()
    {
    }
}
