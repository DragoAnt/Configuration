using System.Reflection;

namespace DragoAnt.Configuration.Expressions.Registration;

/// <summary>The public settings of the extensions before a call, to bring them back when the call throws.</summary>
internal sealed class ExtensionSettings
{
    private readonly List<(ExpressionExtension Extension, PropertyInfo Property, object? Value)> _values = [];

    public ExtensionSettings(IEnumerable<ExpressionExtension> extensions)
    {
        foreach (var extension in extensions)
        {
            foreach (var property in extension.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(IsSetting))
            {
                if (TryRead(extension, property, out var value))
                    _values.Add((extension, property, value));
            }
        }
    }

    public void Restore()
    {
        foreach (var (extension, property, value) in _values)
        {
            if (!TryRead(extension, property, out var current) || !Equals(current, value))
                TrySet(extension, property, value);
        }
    }

    private static bool IsSetting(PropertyInfo property) =>
        property.GetGetMethod() is not null && property.GetSetMethod() is not null && property.GetIndexParameters().Length == 0;

    // The property is code of others: its exception must not replace the error of the call.
    private static bool TryRead(ExpressionExtension extension, PropertyInfo property, out object? value)
    {
        try
        {
            value = property.GetValue(extension);
            return true;
        }
        catch (TargetInvocationException)
        {
            value = null;
            return false;
        }
    }

    private static void TrySet(ExpressionExtension extension, PropertyInfo property, object? value)
    {
        try
        {
            property.SetValue(extension, value);
        }
        catch (TargetInvocationException)
        {
            // The other settings still come back.
        }
    }
}
