using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed class FunctionCaller(ExpressionOptions options, ResultCache cache)
{
    private const string InFunction = "";
    private const string InFallback = " in its fallback";

    /// <summary>Calls the function and its fallback in code; the time is null when the result was kept.</summary>
    public Result Call(FunctionEntry function, string[] arguments, out TimeSpan? time)
    {
        var limit = function.Extension?.CommandTimeout ?? options.CommandTimeout;
        return cache.Get(function, arguments, limit, skipped => Run(function, arguments, limit, skipped), out time);
    }

    public void KeepReplacedFailure(FunctionEntry function, string[] arguments, Result failure) =>
        cache.KeepReplacedFailure(function, arguments, failure);

    private Result Run(FunctionEntry function, string[] arguments, TimeSpan limit, Failure? skipped)
    {
        var (value, failure) = skipped is null ? Invoke(function.Invoke, arguments, limit, InFunction) : (null, skipped);
        if (value is not null)
            return new(value);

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
        catch (ExpressionException error)
        {
            return (null, Describe(error, part));
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            return (null, new(
                $"took longer than {Errors.Seconds(limit)} s",
                place => Errors.TookTooLong(place, part, limit),
                IsTimeout: true));
        }
        catch (Exception error)
        {
            var type = error.GetType().Name;
            return (null, new($"failed with {type}", place => Errors.FunctionFailed(place, part, type)));
        }
    }

    private static Failure Describe(ExpressionException error, string part) => error.Detail is { } detail
        ? new(ReasonOf(detail), place => Errors.FailedInContext(place, part, detail))
        : new($"failed with {nameof(ExpressionException)}", _ => new(error.Message, error.Keys));

    private static string ReasonOf(ErrorDetail detail) => detail.IsByAuthor
        ? $"failed: {detail.Problem.TrimEnd().TrimEnd('.')}"
        : $"failed, see {Errors.LinkTo(detail.Anchor)}";
}
