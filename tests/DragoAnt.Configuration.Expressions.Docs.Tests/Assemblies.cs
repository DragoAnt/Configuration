using System.Reflection;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>The assemblies that this test project runs with.</summary>
internal static class Assemblies
{
    /// <summary>The files of the framework, of the packages and of the three projects.</summary>
    public static IReadOnlyList<string> All { get; } =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The three packages.</summary>
    public static IReadOnlyList<Assembly> Packages { get; } =
        [typeof(ExpressionOptions).Assembly, typeof(AwsExtension).Assembly, typeof(AzureExtension).Assembly];

    /// <summary>Options with every extension of the three packages.</summary>
    public static ExpressionOptions CreateOptionsWithAllExtensions()
    {
        var options = new ExpressionOptions();
        var add = typeof(ExpressionOptions).GetMethod(nameof(ExpressionOptions.AddExtension))!;
        foreach (var extension in Packages.SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => type.IsSubclassOf(typeof(ExpressionExtension)) && !type.IsAbstract))
        {
            add.MakeGenericMethod(extension).Invoke(options, [null]);
        }

        return options;
    }
}
