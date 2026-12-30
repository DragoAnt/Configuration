using System.Collections.Concurrent;
using System.Diagnostics;
using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed record EvaluationSettings(ExpressionMode Mode, string? EnvironmentName);

/// <summary>A key that config() got from another expression; it can be a secret, so an error shows the other two.</summary>
internal readonly record struct ComputedRead(string ComputedKey, string Key, string Expression);

internal sealed class TemplateEvaluator(
    ExpressionOptions options,
    FunctionRegistry registry,
    ResultCache cache,
    ResolutionLog log,
    IRawValues values,
    Func<EvaluationSettings> settings)
{
    // A function can read another configuration on the same thread, so each key has its evaluator.
    [ThreadStatic]
    private static List<(TemplateEvaluator Evaluator, string Key)>? _reading;

    [ThreadStatic]
    private static List<ResolutionLog>? _unwritten;

    private readonly FunctionCaller _caller = new(options, cache);
    private readonly ConcurrentDictionary<string, bool> _referencedKeys = new(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<ComputedRead, bool> _computedReads = new();

    public IReadOnlyCollection<string> ReferencedKeys => [.. _referencedKeys.Keys];

    public IReadOnlyCollection<ComputedRead> ComputedReads => [.. _computedReads.Keys];

    public string Evaluate(string key, RawValue raw) => Evaluate(key, raw, null);

    private string Evaluate(string key, RawValue raw, Computation? computation)
    {
        if (raw.Text is not { } text || !TemplateParser.NeedsParsing(text))
            return raw.Text ?? "";

        var parsed = TemplateParser.Parse(text);
        if (parsed.Template is not { } template)
            throw Errors.Syntax(key, raw.Source, parsed.Error!);

        var origin = new Origin(key, raw, parsed.Prefix, computation);
        var (mode, environmentName) = settings();
        if (mode == ExpressionMode.Verify && template.Parts.OfType<ExpressionPart>().FirstOrDefault() is { } first)
            throw Errors.NotLocal(PlaceOf(first, origin), environmentName, options.LocalEnvironments);

        Check(template, origin);

        var reading = _reading ??= [];
        reading.Add((this, key));
        try
        {
            var value = Replace(template, origin);
            if (template.HasExpressions)
                log.CountValue(key);
            return value;
        }
        finally
        {
            reading.RemoveAt(reading.Count - 1);
            WriteLog(isOutermost: reading.Count == 0);
        }
    }

    // A logger is code of others: it must not run while a function of this thread still holds its call.
    private void WriteLog(bool isOutermost)
    {
        var unwritten = _unwritten ??= [];
        if (!unwritten.Contains(log))
            unwritten.Add(log);
        if (!isOutermost)
            return;

        _unwritten = null;
        foreach (var each in unwritten)
            each.Write();
    }

    private string Replace(Template template, Origin origin) => string.Concat(template.Parts.Select(part => part switch
    {
        LiteralPart literal => literal.Text,
        ExpressionPart expression => Replace(expression, origin),
        _ => throw new UnreachableException(),
    }));

    private void Check(Template template, Origin origin)
    {
        foreach (var part in template.Parts.OfType<ExpressionPart>())
        {
            var function = FindFunction(part);
            if (function is null && part.Name != Names.Config)
                throw Errors.UnknownFunction(origin.Key, origin.Source, part.Position);
            if (part.Format is not null && FindFormat(part) is null)
                throw Errors.UnknownFormat(origin.Key, origin.Source, part.Position);

            var expected = function is null ? 1 : function.ArgumentCount;
            if (expected is { } count && count != part.Arguments.Count)
                throw Errors.ArgumentCount(PlaceOf(part, origin), count, part.Arguments.Count);

            foreach (var argument in part.Arguments)
                Check(argument.Value, origin);
            if (part.Fallback is not null)
                Check(part.Fallback.Value, origin);
        }
    }

    private FunctionEntry? FindFunction(ExpressionPart part) =>
        registry.TryGet(part.Name, out var function) ? function : null;

    private Func<string, string>? FindFormat(ExpressionPart part) =>
        part.Format is not null && registry.TryGetFormat(part.Format, out var format) ? format : null;

    private string Replace(ExpressionPart part, Origin origin)
    {
        var function = FindFunction(part);
        string[] arguments = [.. part.Arguments.Select(argument => Replace(argument.Value, origin))];
        TimeSpan? time = null;
        var result = function is null
            ? new(ReadConfig(arguments[0], part, origin))
            : _caller.Call(function, arguments, out time);
        if (time is { } callTime)
            log.CountCall(callTime);

        var value = result.Value ?? ReplaceFallback(part, result, origin);
        if (FindFormat(part) is { } format)
            value = Format(format, value, part, origin);

        if (function is not null && result is { Value: null, Failure: not null })
            _caller.KeepReplacedFailure(function, arguments, result);
        Log(part, function, result, time, origin);
        return value;
    }

    private string ReplaceFallback(ExpressionPart part, Result result, Origin origin)
    {
        if (part.Fallback is { } fallback && !result.IsError)
            return Replace(fallback.Value, origin);

        var place = PlaceOf(part, origin);
        throw result.Failure is { } failure ? failure.Error(place) : Errors.NoValue(place);
    }

    private void Log(ExpressionPart part, FunctionEntry? function, Result result, TimeSpan? time, Origin origin)
    {
        var (key, expression) = origin.Computation ?? new(origin.Key, part.ToMaskedText(origin.Prefix));
        if (result.Failure is { } failure)
        {
            var kind = result.IsFallback ? FallbackKind.InCode : FallbackKind.InText;
            log.AddFallback(key, expression, kind, failure.Reason);
            return;
        }

        // The expression with the computation has its own entry.
        if (origin.Computation is not null)
            return;

        var isPublic = function?.Extension is { HasPublicResults: true } && !result.IsFallback && !HidesArguments(part);
        log.AddReplaced(key, expression, origin.Raw, isPublic ? result.Value : null, time);
    }

    // A public function can return its argument, and that can be a secret of another function.
    private static bool HidesArguments(ExpressionPart part) =>
        part.Arguments.Any(argument => argument.IsQuoted || argument.Value.HasExpressions);

    private string? ReadConfig(string key, ExpressionPart part, Origin origin)
    {
        if (!part.Arguments[0].Value.HasExpressions)
        {
            _referencedKeys.TryAdd(key, true);
            return ReadKey(key, origin, null);
        }

        var expression = part.ToMaskedText(origin.Prefix);
        _computedReads.TryAdd(new(key, origin.Key, expression), true);
        try
        {
            return ReadKey(key, origin, origin.Computation ?? new(origin.Key, expression));
        }
        catch (ExpressionException)
        {
            throw Errors.ComputedKeyFailed(PlaceOf(part, origin));
        }
    }

    private string? ReadKey(string key, Origin origin, Computation? computation)
    {
        var path = _reading!.Where(entry => entry.Evaluator == this).Select(entry => entry.Key).ToList();
        var start = path.FindLastIndex(read => string.Equals(read, key, StringComparison.OrdinalIgnoreCase));
        if (start >= 0)
            throw Errors.Cycle(origin.Key, origin.Source, path.Skip(start).Append(path[start]));

        var raw = values.ReadFinal(key);
        return raw.Text is null ? null : Evaluate(key, raw, computation);
    }

    private string Format(Func<string, string> format, string value, ExpressionPart part, Origin origin)
    {
        try
        {
            return format(value);
        }
        catch (Exception error)
        {
            throw Errors.FormatFailed(PlaceOf(part, origin), error.GetType().Name);
        }
    }

    private ErrorPlace PlaceOf(ExpressionPart part, Origin origin) => new(
        origin.Key,
        origin.Source,
        IsKnown(part) ? part.ToMaskedText(origin.Prefix) : $"the expression at position {part.Position}");

    // The text of an unknown name can be part of a real password.
    private bool IsKnown(ExpressionPart part) =>
        (part.Name == Names.Config || registry.TryGet(part.Name, out _))
        && (part.Format is null || registry.TryGetFormat(part.Format, out _))
        && part.Arguments.SelectMany(argument => argument.Value.Parts).OfType<ExpressionPart>().All(IsKnown);

    /// <summary>The place that computed the key of a value; the log shows it instead of that key.</summary>
    private sealed record Computation(string Key, string Expression);

    private readonly record struct Origin(string Key, RawValue Raw, char Prefix, Computation? Computation)
    {
        public string Source => Raw.Source;
    }
}
