using System.Diagnostics;
using System.Text;

namespace DragoAnt.Configuration.Expressions.Parsing;

internal sealed record Template(IReadOnlyList<TemplatePart> Parts)
{
    public bool HasExpressions => Parts.Any(part => part is ExpressionPart);
}

internal abstract record TemplatePart;

internal sealed record LiteralPart(string Text) : TemplatePart;

internal sealed record ExpressionPart(
    string Name,
    IReadOnlyList<Argument> Arguments,
    Argument? Fallback,
    string? Format,
    int Position) : TemplatePart
{
    public string ToMaskedText(char prefix)
    {
        var text = new StringBuilder().Append(prefix).Append('{').Append(Name);
        if (Arguments.Count > 0)
            text.Append('(').AppendJoin(", ", Arguments.Select(argument => Mask(argument, prefix))).Append(')');
        if (Fallback is not null)
            text.Append(" ?? ***");
        if (Format is not null)
            text.Append(" | ").Append(Format);
        return text.Append('}').ToString();
    }

    private static string Mask(Argument argument, char prefix) => argument.IsQuoted
        ? "***"
        : string.Concat(argument.Value.Parts.Select(part => part switch
        {
            // Bare text can only hold "~{" when it was written as an escape.
            LiteralPart literal => literal.Text.Replace($"{prefix}{{", $"{prefix}{{{{", StringComparison.Ordinal),
            ExpressionPart expression => expression.ToMaskedText(prefix),
            _ => throw new UnreachableException(),
        }));
}

internal sealed record Argument(Template Value, bool IsQuoted);
