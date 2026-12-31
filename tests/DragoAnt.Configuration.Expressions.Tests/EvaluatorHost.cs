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
        () => Settings);

    public string? Preset => null;

    public bool RemembersReads => false;

    public IEnumerable<string> VariableNames => Values.Keys.Select(Options.Section.FindVariable).OfType<string>();

    public string Evaluate(string text, string key = "Main") => Evaluator.Evaluate(key, new(text, Source), this);

    public string EvaluateKey(string key) => Evaluator.Evaluate(key, ReadFinal(key), this);

    public ExpressionException Fail(string text, string key = "Main")
    {
        var evaluate = () => Evaluate(text, key);
        return evaluate.Should().Throw<ExpressionException>().Which;
    }

    public ExpressionException FailKey(string key) => Fail(Values[key], key);

    /// <summary>For the calls after a timeout that must give a value: on a busy machine even an answer at once is late for a short limit.</summary>
    public void SetLongLimit()
    {
        Options.FunctionTimeout = TimeSpan.FromMinutes(1);
        Options.AddExtension<ContosoExtension>(x => x.FunctionTimeout = null);
    }

    public RawValue ReadFinal(string key) => new(Values.GetValueOrDefault(key), Source);
}
