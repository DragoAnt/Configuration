// .NET 11 has it, and Polyfill brings it to .NET Standard.
#if NET10_0
namespace System.Runtime.CompilerServices;

/// <summary>The compiler writes it on a closed type.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class IsClosedTypeAttribute : Attribute
{
    public Type[] DerivedTypes { get; set; } = [];
}
#endif
