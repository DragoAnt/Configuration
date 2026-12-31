namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The build for .NET Standard uses the methods of the runtime where it has them.</summary>
public sealed class RuntimeMethodTests
{
#if NETFRAMEWORK
    [Fact]
    public void Dotnet_framework_has_none_of_the_methods()
    {
        ProcessCompatibility.KillOfRuntime.Should().BeNull();
        HttpCompatibility.SendOfRuntime.Should().BeNull();
        UnixModeCompatibility.ReaderOfRuntime.Should().BeNull();
        LinkCompatibility.ResolverOfRuntime.Should().BeNull();
    }
#else
    [Fact]
    public void Dotnet_has_all_the_methods()
    {
        ProcessCompatibility.KillOfRuntime.Should().NotBeNull();
        HttpCompatibility.SendOfRuntime.Should().NotBeNull();
        UnixModeCompatibility.ReaderOfRuntime.Should().NotBeNull();
        LinkCompatibility.ResolverOfRuntime.Should().NotBeNull();
    }

    [Fact]
    public void On_unix_the_rights_of_a_file_are_the_real_ones()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no such rights.");
            return;
        }

        using var temp = new TempFolder();
        var file = temp.Add("tool");
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.OtherExecute;
        File.SetUnixFileMode(file, mode);

        ((int)UnixModeCompatibility.Read(file, UnixModeCompatibility.ReaderOfRuntime)).Should().Be((int)mode);
    }

    [Fact]
    public void An_error_of_the_runtime_is_not_wrapped()
    {
        var read = () => UnixModeCompatibility.Read("contoso-missing", UnixModeCompatibility.ReaderOfRuntime);

        if (OperatingSystem.IsWindows())
            read.Should().Throw<PlatformNotSupportedException>();
        else
            read.Should().Throw<FileNotFoundException>();
    }
#endif

    [Fact]
    public void Rights_that_cannot_be_read_are_an_error()
    {
        using var temp = new TempFolder();
        var file = temp.Add("tool");

        var read = () => UnixModeCompatibility.Read(file, reader: null);

        read.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("'tool'").And.Contain("Fix: ").And.EndWith("#permissions-unknown").And.NotContain(temp.Path);
    }
}
