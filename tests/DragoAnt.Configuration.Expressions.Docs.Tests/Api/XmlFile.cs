using System.Globalization;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Gives the compiler the doc comments of the XML file next to an assembly.</summary>
internal sealed class XmlFile(string path) : DocumentationProvider
{
    private readonly Dictionary<string, string> _members = XDocument.Load(path).Descendants("member")
        .ToDictionary(member => member.Attribute("name")!.Value, member => member.ToString(), StringComparer.Ordinal);

    public override bool Equals(object? obj) => ReferenceEquals(this, obj);

    public override int GetHashCode() => path.GetHashCode(StringComparison.Ordinal);

    protected override string GetDocumentationForSymbol(
        string documentationMemberID,
        CultureInfo preferredCulture,
        CancellationToken cancellationToken = default) => _members.GetValueOrDefault(documentationMemberID, "");
}
