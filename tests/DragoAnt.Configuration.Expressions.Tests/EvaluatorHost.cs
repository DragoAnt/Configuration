using DragoAnt.Configuration.Expressions.Evaluation;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed class EvaluatorHost : IRawValues
{
    private const string Source = "test.json";

    private TemplateEvaluator? _evaluator;

    public ExpressionOptions Options { get; } = new();

    public EvaluationSettings Settings { get; set; } = new(ExpressionMode.Expand, "Development");

    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ManualTime Time { get; } = new();

    public TimeSpan? ExtraWait { get; init; }

    public TemplateEvaluator Evaluator => _evaluator ??= new(
        Options,
        Options.Registry,
        new(Time, ExtraWait),
        new(),
        new(Options),
        this,
        () => Settings);

    public string Evaluate(string text, string key = "Main") => Evaluator.Evaluate(key, new(text, Source));

    public string EvaluateKey(string key) => Evaluator.Evaluate(key, ReadFinal(key));

    public ExpressionException Fail(string text, string key = "Main")
    {
        var evaluate = () => Evaluate(text, key);
        return evaluate.Should().Throw<ExpressionException>().Which;
    }

    public ExpressionException FailKey(string key) => Fail(Values[key], key);

    public RawValue ReadBefore(string key) => throw new NotSupportedException();

    public RawValue ReadFinal(string key) => new(Values.GetValueOrDefault(key), Source);
}
