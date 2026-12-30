using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Checks that every public type and member has a sentence, an example and a link to a section of the site.</summary>
internal static class DocCommentCheck
{
    private static readonly SymbolDisplayFormat FullFormat = new(
        SymbolDisplayGlobalNamespaceStyle.Omitted,
        SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        SymbolDisplayGenericsOptions.IncludeTypeParameters
            | SymbolDisplayGenericsOptions.IncludeTypeConstraints
            | SymbolDisplayGenericsOptions.IncludeVariance,
        (SymbolDisplayMemberOptions)0xFF,
        SymbolDisplayDelegateStyle.NameAndSignature,
        SymbolDisplayExtensionMethodStyle.StaticMethod,
        (SymbolDisplayParameterOptions)0x7F,
        SymbolDisplayPropertyStyle.ShowReadWriteDescriptor,
        kindOptions: SymbolDisplayKindOptions.IncludeTypeKeyword,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    /// <summary>Everything that a user of the assembly can see, one line for each type and member.</summary>
    public static IEnumerable<ISymbol> VisibleSymbols(IAssemblySymbol assembly) => TypesIn(assembly.GlobalNamespace)
        .SelectMany(type => type.GetMembers().Where(IsVisible).Where(member => member is not INamedTypeSymbol).Prepend(type));

    /// <summary>The same as text with the id of the doc comment.</summary>
    public static IEnumerable<string> DescribeApi(IAssemblySymbol assembly) => VisibleSymbols(assembly)
        .Select(symbol => $"{symbol.GetDocumentationCommentId()} = {symbol.ToDisplayString(FullFormat)}")
        .Order(StringComparer.Ordinal);

    public static IEnumerable<string> FindProblems(IAssemblySymbol assembly, SiteLinks links) =>
        from type in TypesIn(assembly.GlobalNamespace)
        from symbol in type.GetMembers().Where(IsChecked).Prepend(type)
        let missing = FindMissing(symbol, links).ToList()
        where missing.Count > 0
        select $"{symbol.ToDisplayString()} has no {string.Join(", no ", missing)}.";

    private static IEnumerable<string> FindMissing(ISymbol symbol, SiteLinks links)
    {
        var xml = symbol.GetDocumentationCommentXml();
        var comment = string.IsNullOrWhiteSpace(xml) ? new XElement("member") : XElement.Parse(xml);
        if (string.IsNullOrWhiteSpace(comment.Element("summary")?.Value))
            yield return "summary";
        if (string.IsNullOrWhiteSpace(comment.Element("example")?.Element("code")?.Value))
            yield return "example";
        if (!comment.Descendants("see").Any(see => see.Attribute("href") is { } link && links.IsToSection(link.Value)))
            yield return "link to an existing section";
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
        && !IsImplicitConstructor(member);

    // In metadata nothing tells an implicit constructor from a written one without a comment.
    private static bool IsImplicitConstructor(ISymbol member) =>
        member is IMethodSymbol { MethodKind: MethodKind.Constructor, Parameters.Length: 0 }
        && string.IsNullOrWhiteSpace(member.GetDocumentationCommentXml());

    private static bool IsVisible(ISymbol symbol) => symbol.DeclaredAccessibility switch
    {
        Accessibility.Public => true,
        Accessibility.Protected or Accessibility.ProtectedOrInternal => symbol.ContainingType is { IsSealed: false },
        _ => false,
    };
}
