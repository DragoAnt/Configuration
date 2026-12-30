using System.Text;

namespace DragoAnt.Configuration.Expressions.Parsing;

internal sealed record Template(IReadOnlyList<TemplatePart> Parts)
{
    public bool HasExpressions => Parts.Any(part => part is ExpressionPart);
}

internal closed record TemplatePart;

internal sealed record LiteralPart(string Text) : TemplatePart;

internal sealed record ExpressionPart(
    string Name,
    IReadOnlyList<Argument> Arguments,
    Argument? Fallback,
    IReadOnlyList<FormatName> Formats,
    int Position,
    int Length) : TemplatePart
{
    public string ToMaskedText(char prefix)
    {
        var text = new StringBuilder().Append(prefix).Append('{').Append(Name);
        if (Arguments.Count > 0)
            text.Append('(').AppendJoin(", ", Arguments.Select(argument => Mask(argument, prefix))).Append(')');
        if (Fallback is not null)
            text.Append(" ?? ***");
        foreach (var format in Formats)
            text.Append(" | ").Append(format.Name);
        return text.Append('}').ToString();
    }

    private static string Mask(Argument argument, char prefix) => argument.IsQuoted
        ? "***"
        : string.Concat(argument.Value.Parts.Select(part => part switch
        {
            // Bare text can only hold "~{" when it was written as an escape.
            LiteralPart literal => literal.Text.Replace($"{prefix}{{", $"{prefix}{{{{"),
            ExpressionPart expression => expression.ToMaskedText(prefix),
        }));
}

internal sealed record Argument(Template Value, bool IsQuoted);

internal sealed record FormatName(string Name, int Position);
