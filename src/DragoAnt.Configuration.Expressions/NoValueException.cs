using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Ends a function without a value; the error, when there is no fallback, can be more exact than the general one.</summary>
internal sealed class NoValueException(Func<ErrorPlace, PackageSection, ExpressionException>? error = null) : Exception
{
    public Func<ErrorPlace, PackageSection, ExpressionException>? Error => error;
}
