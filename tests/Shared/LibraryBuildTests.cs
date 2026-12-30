using System.Reflection;
using System.Runtime.Versioning;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class LibraryBuildTests
{
#if NET10_0_OR_GREATER
    private static readonly string Expected = $".NETCoreApp,Version=v{Environment.Version.Major}.0";
#else
    private const string Expected = ".NETStandard,Version=v2.0";
#endif

    [Fact]
    public void The_tests_run_the_build_that_is_meant_for_their_target()
    {
        var libraries = typeof(LibraryBuildTests).Assembly.GetReferencedAssemblies()
            .Where(name => name.Name!.StartsWith("DragoAnt.", StringComparison.Ordinal))
            .Select(Assembly.Load)
            .ToList();

        libraries.Should().NotBeEmpty().And.AllSatisfy(library =>
            library.GetCustomAttribute<TargetFrameworkAttribute>()!.FrameworkName.Should().Be(Expected));
    }
}
