namespace DragoAnt.Configuration.Expressions.Registration;

/// <summary>Chooses the name of the section of the package: from the application, then from an extension, then the default.</summary>
internal static class SectionChoice
{
    public static string NameOf(string? ofApplication, FunctionRegistry registry) =>
        ofApplication ?? OfExtensions(registry).Select(chosen => chosen.Name).FirstOrDefault() ?? PackageSection.DefaultName;

    /// <summary>Two extensions with different names are an error when the application has no name of its own.</summary>
    public static PackageSection Choose(string? ofApplication, FunctionRegistry registry, string? presetKey)
    {
        var chosen = OfExtensions(registry).ToList();
        if (ofApplication is null && chosen.Exists(each => !string.Equals(each.Name, chosen[0].Name, StringComparison.OrdinalIgnoreCase)))
            throw Errors.SectionConflict([.. chosen.Select(each => $"'{each.Name}' by {each.Owner}")]);

        var section = new PackageSection(NameOf(ofApplication, registry));
        return presetKey is not null && section.Presets.Contains(presetKey)
            ? throw Errors.BadPresetKey(presetKey, section.Presets.Path)
            : section;
    }

    public static string Check(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return PackageSection.IsValid(name) ? name : throw Errors.BadSectionName(name);
    }

    private static IEnumerable<(string Name, string Owner)> OfExtensions(FunctionRegistry registry) =>
        from extension in registry.Extensions
        let name = extension.ChosenSection
        where name is not null
        select (Check(name), extension.Owner);
}
