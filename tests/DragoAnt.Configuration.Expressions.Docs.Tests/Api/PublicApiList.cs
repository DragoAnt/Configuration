using Microsoft.CodeAnalysis;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>The public API as lines of text, to compare it with the list in the repository.</summary>
internal static class PublicApiList
{
    public const string File = "tests/DragoAnt.Configuration.Expressions.Docs.Tests/Api/PublicApi.txt";

    private static readonly SymbolDisplayFormat Members = new(
        SymbolDisplayGlobalNamespaceStyle.Omitted,
        SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeTypeConstraints,
        SymbolDisplayMemberOptions.IncludeType
            | SymbolDisplayMemberOptions.IncludeModifiers
            | SymbolDisplayMemberOptions.IncludeAccessibility
            | SymbolDisplayMemberOptions.IncludeParameters
            | SymbolDisplayMemberOptions.IncludeContainingType
            | SymbolDisplayMemberOptions.IncludeConstantValue
            | SymbolDisplayMemberOptions.IncludeRef,
        extensionMethodStyle: SymbolDisplayExtensionMethodStyle.StaticMethod,
        parameterOptions: SymbolDisplayParameterOptions.IncludeExtensionThis
            | SymbolDisplayParameterOptions.IncludeParamsRefOut
            | SymbolDisplayParameterOptions.IncludeType
            | SymbolDisplayParameterOptions.IncludeName
            | SymbolDisplayParameterOptions.IncludeDefaultValue,
        propertyStyle: SymbolDisplayPropertyStyle.ShowReadWriteDescriptor,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    // Only a type has its namespace, so that the lines stay short.
    private static readonly SymbolDisplayFormat Types = Members
        .WithKindOptions(SymbolDisplayKindOptions.IncludeTypeKeyword)
        .AddGenericsOptions(SymbolDisplayGenericsOptions.IncludeVariance);

    /// <summary>One line for each type and member, with its signature; a type also has its namespace and its base type.</summary>
    public static IEnumerable<string> Describe(IAssemblySymbol assembly) => DocCommentCheck.VisibleSymbols(assembly)
        .Where(symbol => symbol is not IMethodSymbol { AssociatedSymbol: not null }
            and not IMethodSymbol { ContainingType.TypeKind: TypeKind.Enum })
        .Select(symbol => symbol is INamedTypeSymbol type ? DescribeType(type) : symbol.ToDisplayString(Members));

    /// <summary>What is only in the code as '+', and what is only in the list as '-'.</summary>
    public static IEnumerable<string> FindChanges(IReadOnlyCollection<string> list, IReadOnlyCollection<string> code) =>
        code.Except(list, StringComparer.Ordinal).Select(line => $"+ {line}")
            .Concat(list.Except(code, StringComparer.Ordinal).Select(line => $"- {line}"));

    private static string DescribeType(INamedTypeSymbol type)
    {
        var modifier = type switch
        {
            { TypeKind: not TypeKind.Class } => "",
            { IsStatic: true } => "static ",
            { IsAbstract: true } => "abstract ",
            { IsSealed: true } => "sealed ",
            _ => "",
        };
        var parent = type is { TypeKind: TypeKind.Class, BaseType: { SpecialType: not SpecialType.System_Object } known }
            ? $" : {known.ToDisplayString(Members)}"
            : "";
        return $"{modifier}{type.ToDisplayString(Types)}{parent} in {type.ContainingNamespace.ToDisplayString()}";
    }
}
