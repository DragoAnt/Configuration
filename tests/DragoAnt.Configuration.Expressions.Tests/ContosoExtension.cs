namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed class ContosoContext(ExpressionContext context) : ExpressionContext(context)
{
    public string Team => $"team of {ContentRoot}";
}

internal sealed class ContosoExtension : ExpressionExtension<ContosoContext>
{
    public int BuiltInRuns { get; private set; }

    protected override ContosoContext CreateContext(ExpressionContext context) => new(context);

    protected internal override void AddBuiltInFunctions()
    {
        BuiltInRuns++;
        AddFunc("a", _ => "A").AddFunc("b", _ => "B").AddFunc("c", _ => "C");
    }
}
