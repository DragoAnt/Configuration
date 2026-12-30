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
        Func<string, string?> readSetting,
        out TimeSpan? time)
    {
        time = null;
        if (hasText && replaced.Find(function, arguments) is { } earlier)
            return earlier;

        var limit = function.Extension?.CommandTimeout ?? options.CommandTimeout;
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
        Func<string, string?> readSetting)
    {
        var settings = new ConcurrentQueue<string>();
        return RunWithFallback(function, arguments, limit, skipped, token => new(options.ContentRoot, token, name =>
        {
            settings.Enqueue(name);
            return readSetting(name);
        })) with { Settings = settings };
    }

    private static Result RunWithFallback(
        FunctionEntry function,
        string[] arguments,
        TimeSpan limit,
        Failure? skipped,
        Func<CancellationToken, ExpressionContext> createContext)
    {
        var (value, failure) = skipped is null
            ? Invoke(function.Invoke, arguments, limit, InFunction, createContext)
            : (null, skipped);
        if (value is not null || failure is { IsMistake: true })
            return new(value, failure);

        var blocksExtension = failure is { IsTimeout: true };
        if (function.Fallback is { } fallback)
        {
            var (replacement, fallbackFailure) = Invoke(fallback.Invoke, arguments, limit, InFallback, createContext);
            if (replacement is not null)
                return new(replacement, failure) { IsFallback = true, BlocksExtension = blocksExtension };
            failure = fallbackFailure ?? failure;
        }

        return new(null, failure)
        {
            AllowsTextAfterFailure = failure is not { IsMistake: true } && function.Extension is { FallbackOnFailure: true },
            BlocksExtension = blocksExtension,
        };
    }

    private static (string? Value, Failure? Failure) Invoke(
        Func<ExpressionContext, IReadOnlyList<string>, string?> invoke,
        string[] arguments,
        TimeSpan limit,
        string part,
        Func<CancellationToken, ExpressionContext> createContext)
    {
        var token = CancellationToken.None;
        try
        {
            using var deadline = new Deadline(limit);
            token = deadline.Token;
            return (invoke(createContext(token), arguments), null);
        }
        catch (Exception error) when (Unwrap(error) is NoValueException)
        {
            return (null, null);
        }
        catch (Exception error) when (FindMistake(error) is { } mistake)
        {
            return (null, Rethrow(mistake));
        }
        catch (Exception error) when (Unwrap(error) is ExpressionException described)
        {
            return (null, Describe(described, part));
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            return (null, new($"took longer than {Errors.Seconds(limit)} s{part}", place => Errors.TookTooLong(place, part, limit))
            {
                IsTimeout = true,
            });
        }
        catch (Exception error)
        {
            var type = error.GetType().Name;
            return (null, new($"failed{part} with {type}", place => Errors.FunctionFailed(place, part, type)));
        }
    }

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
