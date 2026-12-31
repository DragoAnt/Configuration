namespace DragoAnt.Configuration.Expressions;

internal static class LinkCompatibility
{
    /// <summary>The method of .NET; .NET Framework does not have it.</summary>
    internal static Func<string, bool, FileSystemInfo?>? ResolverOfRuntime { get; } =
        typeof(Directory).GetMethod("ResolveLinkTarget", [typeof(string), typeof(bool)])
            ?.CreateDelegate(typeof(Func<string, bool, FileSystemInfo?>)) as Func<string, bool, FileSystemInfo?>;

    extension(Directory)
    {
        /// <summary>Returns null for a folder that is no link, and on .NET Framework for every folder.</summary>
        public static FileSystemInfo? ResolveLinkTarget(string path, bool returnFinalTarget) =>
            ResolverOfRuntime?.Invoke(path, returnFinalTarget);
    }
}
