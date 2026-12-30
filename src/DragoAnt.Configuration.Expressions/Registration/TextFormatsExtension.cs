using System.Text;

namespace DragoAnt.Configuration.Expressions.Registration;

/// <summary>The formats that change the text of a value.</summary>
internal sealed class TextFormatsExtension : BuiltInFormats
{
    // The limit of a name in DNS and Kubernetes.
    private const int LongestSlug = 63;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public override string Switch => nameof(ExpressionOptions.TextFormats);

    protected internal override void AddBuiltInFunctions() => this
        .AddFormat("lower", value => value.ToLowerInvariant())
        .AddFormat("upper", value => value.ToUpperInvariant())
        .AddFormat("slug", ToSlug)
        .AddFormat("trim", value => value.Trim())
        .AddFormat("base64", ToBase64)
        .AddFormat("unbase64", FromBase64);

    private static string ToSlug(string value)
    {
        var slug = new StringBuilder(LongestSlug);
        foreach (var character in value)
        {
            if (slug.Length == LongestSlug)
                break;
            if (char.IsAsciiLetterOrDigit(character))
                slug.Append(char.ToLowerInvariant(character));
            else if (slug.Length > 0 && slug[^1] != '-')
                slug.Append('-');
        }

        if (slug.Length == 0)
            throw Errors.EmptySlug();
        if (slug[^1] == '-')
            slug.Length--;
        return slug.ToString();
    }

    private static string ToBase64(string value)
    {
        try
        {
            return Convert.ToBase64String(StrictUtf8.GetBytes(value));
        }
        catch (EncoderFallbackException)
        {
            throw Errors.NotUnicode();
        }
    }

    private static string FromBase64(string value)
    {
        try
        {
            return StrictUtf8.GetString(Convert.FromBase64String(value));
        }
        catch (Exception error) when (error is FormatException or DecoderFallbackException)
        {
            throw Errors.NotBase64();
        }
    }
}
