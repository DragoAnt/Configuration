using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace DragoAnt.Configuration.Expressions;

internal static class UnixModeCompatibility
{
    /// <summary>The method of .NET 7 and later.</summary>
    internal static MethodInfo? ReaderOfRuntime { get; } = typeof(File).GetMethod("GetUnixFileMode", [typeof(string)]);

    extension(File)
    {
        public static UnixFileMode GetUnixFileMode(string path) => Read(path, ReaderOfRuntime);
    }

    /// <summary>Without a reader this is an error: a file whose rights are not known must not run.</summary>
    internal static UnixFileMode Read(string path, MethodInfo? reader)
    {
        if (reader is null)
            throw Errors.PermissionsUnknown(Path.GetFileName(path));

        try
        {
            return (UnixFileMode)Convert.ToInt32(reader.Invoke(null, [path]), CultureInfo.InvariantCulture);
        }
        catch (TargetInvocationException error) when (error.InnerException is { } reason)
        {
            ExceptionDispatchInfo.Capture(reason).Throw();
            throw;
        }
    }
}
