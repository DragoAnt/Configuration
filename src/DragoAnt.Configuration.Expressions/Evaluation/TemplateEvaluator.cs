using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed record EvaluationSettings(ExpressionMode Mode, string? EnvironmentName);

/// <summary>A key that config() or var() got from another expression; it can be a secret, so an error shows the other two.</summary>
internal readonly record struct ComputedRead(string ComputedKey, string Key, string Expression);

internal sealed class TemplateEvaluator(
    ExpressionOptions options,
    FunctionRegistry registry,
    ResultCache cache,
    ReplacedFailures replaced,
    ResolutionLog log,
    Func<EvaluationSettings> settings)
{
    // Nobody can catch an overflow, and a level takes up to 5 KB: a thread of ASP.NET on .NET Framework has 256 KB.
    private const int DeepestNesting = 32;

    // A function can read another configuration on the same thread, so each key has its evaluator.
    [ThreadStatic]
    private static List<(TemplateEvaluator Evaluator, string Key)>? _reading;

    [ThreadStatic]
    private static List<ResolutionLog>? _unwritten;

    [ThreadStatic]
    private static int _nesting;

    private readonly FunctionCaller _caller = new(options, cache, replaced);
    private readonly NotedReads<string> _referencedKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly NotedReads<ComputedRead> _computedReads = new(EqualityComparer<ComputedRead>.Default);

    /// <summary>The keys that the values of these readers have read; without a condition those of all values.</summary>
    public IReadOnlyCollection<string> ReferencedKeysOf(Func<string, bool>? isReader) => _referencedKeys.By(isReader);

    public IReadOnlyCollection<ComputedRead> ComputedReadsOf(Func<string, bool>? isReader) => _computedReads.By(isReader);

    public string Evaluate(string key, RawValue raw, IRawValues values) => Evaluate(key, raw, values, null);

    private string Evaluate(string key, RawValue raw, IRawValues values, ComputingExpression? computing)
    {
        if (raw.Text is not { } text || !TemplateParser.NeedsParsing(text))
            return raw.Text ?? "";

        var parsed = TemplateParser.Parse(text);
        if (parsed.Template is not { } template)
            throw Errors.Syntax(key, raw.Source, parsed.Error!);

        var origin = new Origin(key, raw, values, parsed.Prefix, computing);
        var (mode, environmentName) = settings();
        if (mode == ExpressionMode.Reject && template.Parts.OfType<ExpressionPart>().FirstOrDefault() is { } first)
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

    /// <summary>Says if the text would call a function of this configuration; nothing is run.</summary>
    public bool CallsKnownFunction(string text) =>
        TemplateParser.NeedsParsing(text) && TemplateParser.Parse(text).Template is { } template && CallsKnownFunction(template);

    private bool CallsKnownFunction(Template template) => template.Parts.OfType<ExpressionPart>().Any(part =>
        IsBuiltIn(part.Name)
        || FindFunction(part) is not null
        || part.Arguments.Append(part.Fallback).OfType<Argument>().Any(argument => CallsKnownFunction(argument.Value)));

    /// <summary>Writes the waiting entries, or leaves them to the outermost read of this thread.</summary>
    public void WriteLog() => WriteLog(isOutermost: _reading is null or { Count: 0 });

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

    // No LINQ on the way down: its frames would come again for each expression inside of another one.
    private string Replace(Template template, Origin origin)
    {
        var texts = new string[template.Parts.Count];
        for (var index = 0; index < texts.Length; index++)
        {
            texts[index] = template.Parts[index] switch
            {
                LiteralPart literal => literal.Text,
                ExpressionPart expression => Replace(expression, origin),
            };
        }

        return string.Concat(texts);
    }

    private void Check(Template template, Origin origin)
    {
        foreach (var part in template.Parts.OfType<ExpressionPart>())
        {
            var function = FindFunction(part);
            if (function is null && !IsBuiltIn(part.Name))
            {
                throw part.Name == Names.Preset
                    ? Errors.PresetFunctionOff(origin.Key, origin.Source, part.Position)
                    : Errors.UnknownFunction(origin.Key, origin.Source, part.Position);
            }

            if (part.Formats.FirstOrDefault(format => !IsKnown(format)) is { } unknown)
                throw UnknownFormat(unknown, origin);

            var expected = function is null ? BuiltInArgumentCount(part.Name) : function.ArgumentCount;
            if (expected is { } count && count != part.Arguments.Count)
                throw Errors.ArgumentCount(PlaceOf(part, origin), count, part.Arguments.Count);
            if (part.Arguments is [{ Value.Parts: [LiteralPart literal] }])
                CheckVariableName(literal.Text, part, origin);

            foreach (var argument in part.Arguments)
                Check(argument.Value, origin);
            if (part.Fallback is not null)
                Check(part.Fallback.Value, origin);
        }
    }

    private ExpressionException UnknownFormat(FormatName format, Origin origin) =>
        registry.FindSwitchOf(format.Name) is { } switchName
            ? Errors.SwitchedOffFormat(origin.Key, origin.Source, format.Position, format.Name, switchName)
            : Errors.UnknownFormat(origin.Key, origin.Source, format.Position, registry.FormatNames);

    private void CheckVariableName(string name, ExpressionPart part, Origin origin)
    {
        if (part.Name == Names.Var && name.Length == 0)
            throw Errors.EmptyVariableName(PlaceOf(part, origin), options.Section.Vars);
    }

    private string KeyOf(string name, string argument) => name == Names.Var ? $"{options.Section.Vars}:{argument}" : argument;

    private bool IsBuiltIn(string name) =>
        Names.ReadsKey(name) || (name == Names.Preset && options.PresetKey is not null);

    private static int BuiltInArgumentCount(string name) => Names.ReadsKey(name) ? 1 : 0;

    private FunctionEntry? FindFunction(ExpressionPart part) =>
        registry.TryGet(part.Name, out var function) ? function : null;

    private string Replace(ExpressionPart part, Origin origin)
    {
        if (_nesting >= DeepestNesting)
            throw Errors.ChainTooDeep(origin.Key, origin.Source, KeysInReading().First(), DeepestNesting);

        _nesting++;
        try
        {
            var function = FindFunction(part);
            var arguments = new string[part.Arguments.Count];
            for (var index = 0; index < arguments.Length; index++)
                arguments[index] = Replace(part.Arguments[index].Value, origin);

            TimeSpan? time = null;
            var result = function is null
                ? new(part.Name == Names.Preset ? origin.Values.Preset : ReadConfig(arguments[0], part, origin))
                : _caller.Call(function, arguments, hasText: part.Fallback is not null, name => ReadSetting(name, part, origin), out time);
            if (time is { } callTime)
                log.CountCall(callTime);

            var value = Format(result.Value ?? ReplaceFallback(part, result, origin), part, origin);

            // A kept result can come from another reader, which has seen the settings instead of this one.
            foreach (var name in result.Settings)
            {
                if (origin.Values.RemembersReads)
                    ReadSetting(name, part, origin);
                else
                    Note(options.Section.KeyOf(name), part, origin);
            }

            Log(part, function, result, time, origin);
            return value;
        }
        finally
        {
            _nesting--;
        }
    }

    private string ReplaceFallback(ExpressionPart part, Result result, Origin origin)
    {
        if (part.Fallback is { } fallback && !result.IsError)
            return Replace(fallback.Value, origin);

        var place = PlaceOf(part, origin);
        if (result.Failure is { } failure)
            throw failure.Error(place);
        if (result.NoValueError is { } noValue)
            throw noValue(place, options.Section);

        if (part.Name == Names.Preset)
            throw Errors.NoPreset(place, options.PresetKey!);
        if (!Names.ReadsKey(part.Name))
            throw Errors.NoValue(place, FindNearOfReads(part, result, origin));
        if (HidesArguments(part))
            throw Errors.HiddenKeyNotSet(place);

        var key = KeyOf(part.Name, Replace(part.Arguments[0].Value, origin));
        var name = options.Section.FindVariable(key);
        var description = name is null ? null : registry.FindVariable(name)?.Description;
        var near = name is null || part.Name != Names.Var ? null : FindNearVariable(name, origin);
        throw Errors.KeyNotSet(place, key, description, near);
    }

    /// <summary>The variable that a function probably meant when it read one that is not set.</summary>
    private string? FindNearOfReads(ExpressionPart part, Result result, Origin origin)
    {
        if (HidesArguments(part))
            return null;

        foreach (var key in result.Settings.Select(options.Section.KeyOf))
        {
            if (options.Section.FindVariable(key) is { } name
                && origin.Values.ReadFinal(key).Text is null
                && FindNearVariable(name, origin) is { } near)
            {
                return near;
            }
        }

        return null;
    }

    // A declared name is right: only its value is missing. A source can have the name itself with null.
    private string? FindNearVariable(string name, Origin origin) => registry.FindVariable(name) is not null
        ? null
        : NearName.Find(
            name,
            origin.Values.VariableNames.Concat(registry.Variables.Select(variable => variable.Name))
                .Where(known => !string.Equals(known, name, StringComparison.OrdinalIgnoreCase)));

    private void Log(ExpressionPart part, FunctionEntry? function, Result result, TimeSpan? time, Origin origin)
    {
        var expression = new LoggedExpression(
            origin.Computing?.Key ?? origin.Key,
            part.ToMaskedText(origin.Prefix),
            origin.Raw.Text!.Substring(part.Position, part.Length));
        if (result.Failure is { } failure)
        {
            log.AddFallback(expression, result.IsFallback ? FallbackKind.InCode : FallbackKind.InText, failure.Reason);
            return;
        }

        // The expression that computed the key has its own entry.
        if (origin.Computing is not null)
            return;

        var isPublic = function?.Extension is { HasPublicResults: true }
            && !result.IsFallback
            && !result.HasComputedSetting
            && !HidesArguments(part);
        log.AddReplaced(expression, origin.Raw, isPublic ? result.Value : null, time);
    }

    // A public function can return its argument, and that can be a secret of another function.
    private static bool HidesArguments(ExpressionPart part) =>
        part.Arguments.Any(argument => argument.IsQuoted || argument.Value.HasExpressions);

    private string? ReadConfig(string argument, ExpressionPart part, Origin origin)
    {
        CheckVariableName(argument, part, origin);
        return ReadNoted(KeyOf(part.Name, argument), part, origin).Value;
    }

    /// <summary>Reads a setting for a function as config() reads a key, so a loop is found in the same way.</summary>
    private SettingValue ReadSetting(string name, ExpressionPart part, Origin origin) =>
        ReadNoted(options.Section.KeyOf(name), part, origin);

    private SettingValue ReadNoted(string key, ExpressionPart part, Origin origin)
    {
        if (Note(key, part, origin) is not { } computing)
            return ReadKey(key, origin, null);

        bool isMistake;
        try
        {
            return ReadKey(key, origin, computing);
        }
        catch (ExpressionException error)
        {
            isMistake = error.IsMistake;
        }

        // Not inside the catch block: there a throw keeps the stack of all levels below it.
        throw Errors.ComputedKeyFailed(PlaceOf(part, origin), isMistake);
    }

    /// <summary>Remembers the key for the check, and returns the expression that computed it, or null for a key that can be shown.</summary>
    private ComputingExpression? Note(string key, ExpressionPart part, Origin origin)
    {
        var reader = KeysInReading().FirstOrDefault() ?? origin.Key;
        if (!CanBeComputed(key, part))
        {
            _referencedKeys.Add(key, reader);
            return null;
        }

        var computing = origin.Computing ?? new(origin.Key, part.ToMaskedText(origin.Prefix));
        _computedReads.Add(new(key, computing.Key, computing.Text), reader);
        return computing;
    }

    // A function can use its argument as the name of a variable; the other settings have fixed names.
    private bool CanBeComputed(string key, ExpressionPart part) =>
        part.Arguments.Any(argument => argument.Value.HasExpressions)
        && (Names.ReadsKey(part.Name) || options.Section.FindVariable(key) is not null);

    // A function can read a variable on another thread, and that one has no list yet.
    private IEnumerable<string> KeysInReading() =>
        (_reading ?? []).Where(entry => entry.Evaluator == this).Select(entry => entry.Key);

    private SettingValue ReadKey(string key, Origin origin, ComputingExpression? computing)
    {
        var path = KeysInReading().ToList();
        var start = path.FindLastIndex(read => string.Equals(read, key, StringComparison.OrdinalIgnoreCase));
        if (start >= 0)
            throw Errors.Cycle(origin.Key, origin.Source, path.Skip(start).Append(path[start]));

        var raw = origin.Values.ReadFinal(key);
        return raw.Text is { } text
            ? new(Evaluate(key, raw, origin.Values, computing), TemplateParser.NeedsParsing(text))
            : default;
    }

    private string Format(string value, ExpressionPart part, Origin origin)
    {
        // An own format can return null in spite of its type.
        string? formatted = value;
        foreach (var format in part.Formats)
        {
            if (formatted is null)
                break;
            formatted = Format(format.Name, formatted, part, origin);
        }

        return formatted ?? "";
    }

    private string? Format(string name, string value, ExpressionPart part, Origin origin)
    {
        registry.TryGetFormat(name, out var format);
        try
        {
            return format!(value);
        }
        catch (ExpressionException error) when (error.Detail is { Code: Errors.FormatCode } detail)
        {
            throw Errors.FailedInContext(PlaceOf(part, origin), $" in its format '{name}'", detail);
        }
        catch (Exception error)
        {
            throw Errors.FormatFailed(PlaceOf(part, origin), name, error.GetType().Name);
        }
    }

    private ErrorPlace PlaceOf(ExpressionPart part, Origin origin) => new(
        origin.Key,
        origin.Source,
        IsKnown(part) ? part.ToMaskedText(origin.Prefix) : $"the expression at position {part.Position}");

    // The text of an unknown name can be part of a real password.
    private bool IsKnown(ExpressionPart part) =>
        (IsBuiltIn(part.Name) || registry.TryGet(part.Name, out _))
        && part.Formats.All(IsKnown)
        && part.Arguments.SelectMany(argument => argument.Value.Parts).OfType<ExpressionPart>().All(IsKnown);

    private bool IsKnown(FormatName format) => registry.TryGetFormat(format.Name, out _);

    /// <summary>The value that is evaluated; when an expression computed its key, the log shows the key of that expression.</summary>
    private sealed record Origin(string Key, RawValue Raw, IRawValues Values, char Prefix, ComputingExpression? Computing)
    {
        public string Source => Raw.Source;
    }

    /// <summary>The first expression that computed a key, and the key that has it in its value.</summary>
    private sealed record ComputingExpression(string Key, string Text);
}
