using System.Data.Common;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DragoAnt.Configuration.Expressions.Registration;

/// <summary>The formats that keep a value from changing the text around it.</summary>
internal sealed class EscapeFormatsExtension : BuiltInFormats
{
    public override string Switch => nameof(ExpressionOptions.EscapeFormats);

    protected internal override void AddBuiltInFunctions() => this
        .AddFormat("conn", ForConnectionString)
        .AddFormat("json", value => JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString())
        .AddFormat("url", Uri.EscapeDataString);

    private static string ForConnectionString(string value)
    {
        const string keyword = "k";
        var pair = new StringBuilder();
        DbConnectionStringBuilder.AppendKeyValuePair(pair, keyword, value);
        return pair.ToString(keyword.Length + 1, pair.Length - keyword.Length - 1);
    }
}
