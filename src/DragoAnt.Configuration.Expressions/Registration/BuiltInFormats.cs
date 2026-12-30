namespace DragoAnt.Configuration.Expressions.Registration;

/// <summary>A group of standard formats: an extension like any other, with a switch in the options.</summary>
internal abstract class BuiltInFormats : ExpressionExtension<ExpressionContext>
{
    public bool IsOn { get; set; } = true;

    public abstract string Switch { get; }

    protected override ExpressionContext CreateContext(ExpressionContext context) => context;
}
