using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Checks that every public type and member has a sentence, an example and a link to the site.</summary>
internal static class DocCommentCheck
{
    public static IEnumerable<string> FindProblems(IAssemblySymbol assembly) =>
        from type in TypesIn(assembly.GlobalNamespace)
        from symbol in type.GetMembers().Where(IsChecked).Prepend(type)
        let missing = FindMissing(symbol).ToList()
        where missing.Count > 0
        select $"{symbol.ToDisplayString()} has no {string.Join(", no ", missing)}.";

    private static IEnumerable<string> FindMissing(ISymbol symbol)
    {
        var xml = symbol.GetDocumentationCommentXml();
        var comment = string.IsNullOrWhiteSpace(xml) ? new XElement("member") : XElement.Parse(xml);
        if (string.IsNullOrWhiteSpace(comment.Element("summary")?.Value))
            yield return "summary";
        if (string.IsNullOrWhiteSpace(comment.Element("example")?.Element("code")?.Value))
            yield return "example";
        if (!comment.Descendants("see").Any(see =>
            see.Attribute("href")?.Value.StartsWith(SiteLinks.Site, StringComparison.Ordinal) == true))
        {
            yield return "link";
        }
    }

    private static IEnumerable<INamedTypeSymbol> TypesIn(INamespaceOrTypeSymbol parent) => parent.GetMembers()
        .OfType<INamespaceOrTypeSymbol>()
        .SelectMany(child => child switch
        {
            INamedTypeSymbol type => IsVisible(type) ? TypesIn(type).Prepend(type) : [],
            _ => TypesIn(child),
        });

    private static bool IsChecked(ISymbol member) => IsVisible(member)
        && member is not INamedTypeSymbol
        && member is not { IsImplicitlyDeclared: true } and not { IsOverride: true }
        && member is not IMethodSymbol { AssociatedSymbol: not null }
        && member is not IMethodSymbol { MethodKind: MethodKind.Constructor, Parameters.Length: 0 };

    private static bool IsVisible(ISymbol symbol) => symbol.DeclaredAccessibility switch
    {
        Accessibility.Public => true,
        Accessibility.Protected or Accessibility.ProtectedOrInternal => symbol.ContainingType is { IsSealed: false },
        _ => false,
    };
}
