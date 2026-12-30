namespace DragoAnt.Configuration.Expressions;

internal static class StringSplitCompatibility
{
    extension(StringSplitOptions)
    {
        public static StringSplitOptions TrimEntries => (StringSplitOptions)2;
    }

    // .NET Framework throws for TrimEntries, so it is not passed on.
    public static string[] Split(this string text, char separator, StringSplitOptions options)
    {
        IEnumerable<string> parts = text.Split([separator]);
        if (options.HasFlag(StringSplitOptions.TrimEntries))
            parts = parts.Select(part => part.Trim());
        if (options.HasFlag(StringSplitOptions.RemoveEmptyEntries))
            parts = parts.Where(part => part.Length > 0);
        return [.. parts];
    }
}
