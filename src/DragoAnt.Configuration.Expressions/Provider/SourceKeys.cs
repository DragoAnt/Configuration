using DragoAnt.Configuration.Expressions.Presets;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Provider;

/// <summary>The keys of one source; without recursion, because an environment variable can have a key with thousands of parts.</summary>
internal static class SourceKeys
{
    /// <summary>All keys of the source, each one before the keys below it.</summary>
    public static IEnumerable<string> Of(IConfigurationProvider provider) =>
        Walk(ChildrenOf(provider, null), key => ChildrenOf(provider, key));

    /// <summary>The keys of the section that have no keys below them, without the path of the section.</summary>
    public static IEnumerable<string> LeavesIn(IConfigurationProvider provider, string section) =>
        Walk(ChildrenOf(provider, section), key => ChildrenOf(provider, key))
            .Where(key => PresetSection.Children(provider, key).Count == 0)
            .Select(key => key[(section.Length + 1)..]);

    /// <summary>Says if a key is the section itself or below it.</summary>
    public static bool IsIn(string section, string key) =>
        key.StartsWith(section, StringComparison.OrdinalIgnoreCase)
        && (key.Length == section.Length || key[section.Length] == ':');

    /// <summary>These items and everything below them, each one before its children.</summary>
    public static IEnumerable<T> Walk<T>(IEnumerable<T> first, Func<T, IEnumerable<T>> childrenOf)
    {
        var waiting = new Stack<T>(first.Reverse());
        while (waiting.Count > 0)
        {
            var next = waiting.Pop();
            yield return next;
            foreach (var child in childrenOf(next).Reverse())
                waiting.Push(child);
        }
    }

    private static IEnumerable<string> ChildrenOf(IConfigurationProvider provider, string? parent) =>
        PresetSection.Children(provider, parent).Select(child => parent is null ? child : ConfigurationPath.Combine(parent, child));
}
