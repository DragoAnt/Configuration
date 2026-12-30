using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed class FunctionCaller(ExpressionOptions options, ResultCache cache, ReplacedFailures replaced)
{
    private const string InFunction = "";
    private const string InFallback = " in its fallback";

    /// <summary>Calls the function and its fallback in code; the time is null when nothing was called.</summary>
    public Result Call(FunctionEntry function, string[] arguments, bool hasText, out TimeSpan? time)
    {
        time = null;
        if (hasText && replaced.Find(function, arguments) is { } earlier)
            return earlier;

        var limit = function.Extension?.CommandTimeout ?? options.CommandTimeout;
        var result = cache.Get(function, arguments, limit, skipped => Run(function, arguments, limit, skipped), out time);
        if (hasText && result.IsReplacedByText)
            replaced.Add(function, arguments, result);
        return result;
    }

    private Result Run(FunctionEntry function, string[] arguments, TimeSpan limit, Failure? skipped)
    {
        var (value, failure) = skipped is null ? Invoke(function.Invoke, arguments, limit, InFunction) : (null, skipped);
        if (value is not null || failure is { IsMistake: true })
            return new(value, failure);

        var blocksExtension = failure is { IsTimeout: true };
        if (function.Fallback is { } fallback)
        {
            var (replacement, fallbackFailure) = Invoke(fallback.Invoke, arguments, limit, InFallback);
            if (fallbackFailure is not null)
                return new(null, fallbackFailure) { BlocksExtension = blocksExtension };
            if (replacement is not null)
                return new(replacement, failure) { IsFallback = true, BlocksExtension = blocksExtension };
        }

        return new(null, failure)
        {
            AllowsTextAfterFailure = function.Extension is { FallbackOnFailure: true },
            BlocksExtension = blocksExtension,
        };
    }

    private (string? Value, Failure? Failure) Invoke(
        Func<ExpressionContext, IReadOnlyList<string>, string?> invoke,
        string[] arguments,
        TimeSpan limit,
        string part)
    {
        var token = CancellationToken.None;
        try
        {
            using var timeout = new CancellationTokenSource(limit);
            token = timeout.Token;
            return (invoke(new(options.ContentRoot, token), arguments), null);
        }
        catch (NoValueException)
        {
            return (null, null);
        }
        catch (Exception error) when (FindMistake(error) is { } mistake)
        {
            return (null, Rethrow(mistake));
        }
        catch (ExpressionException error)
        {
            return (null, Describe(error, part));
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            return (null, new($"took longer than {Errors.Seconds(limit)} s", place => Errors.TookTooLong(place, part, limit))
            {
                IsTimeout = true,
            });
        }
        catch (Exception error)
        {
            var type = error.GetType().Name;
            return (null, new($"failed with {type}", place => Errors.FunctionFailed(place, part, type)));
        }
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
        ? new(ReasonOf(detail), place => Errors.FailedInContext(place, part, detail))
        : Rethrow(error);

    private static Failure Rethrow(ExpressionException error) => new(
        $"failed with {nameof(ExpressionException)}",
        _ => new(error.Message, error.Keys) { IsMistake = error.IsMistake })
    {
        IsMistake = error.IsMistake,
    };

    private static string ReasonOf(ErrorDetail detail) => detail.IsByAuthor
        ? $"failed: {detail.Problem.TrimEnd().TrimEnd('.')}"
        : $"failed, see {Errors.LinkTo(detail.Anchor)}";
}
