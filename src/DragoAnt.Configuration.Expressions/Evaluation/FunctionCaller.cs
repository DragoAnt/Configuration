using System.Collections.Concurrent;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed class FunctionCaller(ExpressionOptions options, ResultCache cache, ReplacedFailures replaced)
{
    private const string InFunction = "";
    private const string InFallback = " in its fallback";

    /// <summary>Calls the function and its fallback in code; the time is null when nothing was called.</summary>
    public Result Call(
        FunctionEntry function,
        string[] arguments,
        bool hasText,
        Func<string, SettingValue> readSetting,
        out TimeSpan? time)
    {
        time = null;
        if (hasText && replaced.Find(function, arguments) is { } earlier)
            return earlier;

        var limit = function.Extension?.FunctionTimeout ?? options.FunctionTimeout;
        var result = cache.Get(function, arguments, limit, skipped => Run(function, arguments, limit, skipped, readSetting), out time);
        if (hasText && result.IsReplacedByText)
            replaced.Add(function, arguments, result);
        return result;
    }

    private Result Run(
        FunctionEntry function,
        string[] arguments,
        TimeSpan limit,
        Failure? skipped,
        Func<string, SettingValue> readSetting)
    {
        var settings = new ConcurrentQueue<string>();
        var hasExpression = false;
        var result = RunWithFallback(function, arguments, limit, skipped, token => new(options.ContentRoot, token, name =>
        {
            settings.Enqueue(name);
            var setting = readSetting(name);
            if (setting.HasExpression)
                Volatile.Write(ref hasExpression, true);
            return setting.Value;
        }));
        return result with { Settings = settings, HasComputedSetting = Volatile.Read(ref hasExpression) };
    }

    private static Result RunWithFallback(
        FunctionEntry function,
        string[] arguments,
        TimeSpan limit,
        Failure? skipped,
        Func<CancellationToken, ExpressionContext> createContext)
    {
        var called = skipped is null
            ? Invoke(function.Invoke, arguments, limit, InFunction, createContext)
            : new(null, skipped);
        var failure = called.Failure;
        if (called.Value is not null || failure is { IsMistake: true })
            return called;

        var blocksExtension = failure is { IsTimeout: true };
        if (function.Fallback is { } fallback)
        {
            var replaced = Invoke(fallback.Invoke, arguments, limit, InFallback, createContext);
            if (replaced.Value is not null)
                return new(replaced.Value, failure) { IsFallback = true, BlocksExtension = blocksExtension };
            failure = replaced.Failure ?? failure;
        }

        return new(null, failure)
        {
            AllowsTextAfterFailure = failure is not { IsMistake: true } && function.Extension is { FallbackOnFailure: true },
            BlocksExtension = blocksExtension,
            NoValueError = called.NoValueError,
        };
    }

    private static Result Invoke(
        Func<ExpressionContext, IReadOnlyList<string>, string?> invoke,
        string[] arguments,
        TimeSpan limit,
        string part,
        Func<CancellationToken, ExpressionContext> createContext)
    {
        var token = CancellationToken.None;
        try
        {
            using var deadline = limit == Timeout.InfiniteTimeSpan ? null : new Deadline(limit);
            token = deadline?.Token ?? CancellationToken.None;
            var value = invoke(createContext(token), arguments);
            return token.IsCancellationRequested ? TookTooLong(limit, part) : new(value);
        }
        catch (Exception error) when (Unwrap(error) is NoValueException noValue)
        {
            return token.IsCancellationRequested ? TookTooLong(limit, part) : new(null) { NoValueError = noValue.Error };
        }
        catch (Exception error) when (FindMistake(error) is { } mistake)
        {
            return new(null, Rethrow(mistake));
        }
        catch (Exception error) when (Unwrap(error) is ExpressionException described)
        {
            return new(null, Describe(described, part));
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            return TookTooLong(limit, part);
        }
        catch (Exception error)
        {
            var type = error.GetType().Name;
            return new(null, new($"failed{part} with {type}", place => Errors.FunctionFailed(place, part, type)));
        }
    }

    private static Result TookTooLong(TimeSpan limit, string part) => new(
        null,
        new($"took longer than {Errors.Seconds(limit)} s{part}", place => Errors.TookTooLong(place, part, limit)) { IsTimeout = true });

    // Task.Result and Task.Wait wrap the exception. "No value" counts only alone: it must not hide the failure of another task.
    private static Exception Unwrap(Exception error)
    {
        if (error is not AggregateException all)
            return error;

        var inner = all.Flatten().InnerExceptions;
        return inner.FirstOrDefault(each => each is ExpressionException)
            ?? (inner.Count > 0 && inner.All(each => each is NoValueException) ? inner[0] : error);
    }

    // A function that reads a key on another thread gets the error inside of an AggregateException.
    private static ExpressionException? FindMistake(Exception? error) => error switch
    {
        null => null,
        ExpressionException { IsMistake: true } mistake => mistake,
        AggregateException all => all.InnerExceptions.Select(FindMistake).FirstOrDefault(mistake => mistake is not null),
        _ => FindMistake(error.InnerException),
    };

    private static Failure Describe(ExpressionException error, string part) => error.Detail is { } detail
        ? new($"failed{part}{ReasonOf(detail)}", place => Errors.FailedInContext(place, part, detail))
        : Rethrow(error);

    private static Failure Rethrow(ExpressionException error) => new(
        $"failed with {nameof(ExpressionException)}",
        place => new([.. error.Details.Select(mistake => mistake.For(place.Key))]) { IsMistake = error.IsMistake })
    {
        IsMistake = error.IsMistake,
    };

    private static string ReasonOf(ErrorDetail detail) => detail.IsByAuthor
        ? $": {detail.Problem.TrimEnd().TrimEnd('.')}"
        : $", see {Errors.LinkTo(detail.Code)}";
}
