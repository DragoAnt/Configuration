using System.Data.Common;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DragoAnt.Configuration.Expressions.Registration;

internal static class BuiltInFormats
{
    // The limit of a name in DNS and Kubernetes.
    private const int LongestSlug = 63;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static IReadOnlyDictionary<string, Func<string, string>> All { get; } = new Dictionary<string, Func<string, string>>
    {
        ["conn"] = ForConnectionString,
        ["json"] = value => JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString(),
        ["url"] = Uri.EscapeDataString,
        ["lower"] = value => value.ToLowerInvariant(),
        ["upper"] = value => value.ToUpperInvariant(),
        ["slug"] = ToSlug,
        ["base64"] = ToBase64,
        ["unbase64"] = FromBase64,
        ["trim"] = value => value.Trim(),
    };

    private static string ForConnectionString(string value)
    {
        const string keyword = "k";
        var pair = new StringBuilder();
        DbConnectionStringBuilder.AppendKeyValuePair(pair, keyword, value);
        return pair.ToString(keyword.Length + 1, pair.Length - keyword.Length - 1);
    }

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
