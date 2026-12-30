using System.Collections.Concurrent;
using System.Diagnostics;
using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed record EvaluationSettings(ExpressionMode Mode, string? EnvironmentName);

internal sealed class TemplateEvaluator(
    ExpressionOptions options,
    FunctionRegistry registry,
    ResultCache cache,
    IRawValues values,
    Func<EvaluationSettings> settings)
{
    // A function can read another configuration on the same thread, so each key has its evaluator.
    [ThreadStatic]
    private static List<(TemplateEvaluator Evaluator, string Key)>? _reading;

    private readonly ConcurrentDictionary<string, bool> _referencedKeys = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<string> ReferencedKeys => [.. _referencedKeys.Keys];

    public string Evaluate(string key, RawValue raw)
    {
        if (raw.Text is not { } text || !TemplateParser.NeedsParsing(text))
            return raw.Text ?? "";

        var parsed = TemplateParser.Parse(text);
        if (parsed.Template is not { } template)
            throw Errors.Syntax(key, raw.Source, parsed.Error!);

        var origin = new Origin(key, raw, parsed.Prefix);
        var (mode, environmentName) = settings();
        if (mode == ExpressionMode.Verify && template.Parts.OfType<ExpressionPart>().FirstOrDefault() is { } first)
            throw Errors.NotLocal(PlaceOf(first, origin), environmentName, options.LocalEnvironments);

        Check(template, origin);

        var reading = _reading ??= [];
        reading.Add((this, key));
        try
        {
            return Replace(template, origin);
        }
        finally
        {
            reading.RemoveAt(reading.Count - 1);
        }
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
        var value = function is null ? ReadConfig(arguments[0], origin) : Call(function, arguments, part, origin);
        if (value is null)
        {
            value = part.Fallback is { } fallback
                ? Replace(fallback.Value, origin)
                : throw Errors.NoValue(PlaceOf(part, origin));
        }

        return FindFormat(part) is { } format ? Format(format, value, part, origin) : value;
    }

    private string? ReadConfig(string key, Origin origin)
    {
        _referencedKeys.TryAdd(key, true);

        var path = _reading!.Where(entry => entry.Evaluator == this).Select(entry => entry.Key).ToList();
        var start = path.FindLastIndex(read => string.Equals(read, key, StringComparison.OrdinalIgnoreCase));
        if (start >= 0)
            throw Errors.Cycle(origin.Key, origin.Source, path.Skip(start).Append(path[start]));

        var raw = values.ReadFinal(key);
        return raw.Text is null ? null : Evaluate(key, raw);
    }

    private string? Call(FunctionEntry function, string[] arguments, ExpressionPart part, Origin origin)
    {
        var limit = (function.ExtensionKey as ExpressionExtension)?.CommandTimeout ?? options.CommandTimeout;
        var result = cache.Get(function, arguments, limit, () => Run(function, arguments, limit));
        return result.Error is null ? result.Value : throw result.Error(PlaceOf(part, origin));
    }

    private Result Run(FunctionEntry function, string[] arguments, TimeSpan limit)
    {
        var token = CancellationToken.None;
        try
        {
            using var timeout = new CancellationTokenSource(limit);
            token = timeout.Token;
            return new(function.Invoke(new(options.ContentRoot, token), arguments));
        }
        catch (NoValueException)
        {
            return new(null);
        }
        catch (ExpressionException error)
        {
            return new(null, place => error.Detail is { } detail
                ? Errors.FailedInContext(place, detail)
                : new(error.Message, error.Keys));
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            return new(null, place => Errors.TookTooLong(place, limit), IsTimeout: true);
        }
        catch (Exception error)
        {
            var type = error.GetType().Name;
            return new(null, place => Errors.FunctionFailed(place, type));
        }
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

    private readonly record struct Origin(string Key, RawValue Raw, char Prefix)
    {
        public string Source => Raw.Source;
    }
}
