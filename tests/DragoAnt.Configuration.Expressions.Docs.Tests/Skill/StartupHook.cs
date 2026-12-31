using System.Globalization;

/// <summary>.NET calls it at the start of a program that DOTNET_STARTUP_HOOKS leads here: Windows has no variable for the language.</summary>
internal static class StartupHook
{
    public const string Variable = "CONTOSO_CULTURE";

    public static void Initialize()
    {
        if (Environment.GetEnvironmentVariable(Variable) is not { Length: > 0 } name)
            return;

        var culture = new CultureInfo(name);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
    }
}
