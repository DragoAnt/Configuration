namespace DragoAnt.Configuration.Expressions;

/// <summary>A set of functions that is added with one call.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/extensions/"/></remarks>
/// <example><code>o.AddExtension&lt;GitExtension&gt;();</code></example>
public abstract class ExpressionExtension
{
    private const string TypeSuffix = "Extension";

    private ExpressionOptions? _options;
    private string _owner = "";

    /// <summary>The time a function of this extension has; without it the time of the options counts.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#timeout"/></remarks>
    /// <example><code>o.AddExtension&lt;GitExtension&gt;(git => git.CommandTimeout = TimeSpan.FromMinutes(1));</code></example>
    public TimeSpan? CommandTimeout
    {
        get;
        set => field = value is { } time ? ExpressionOptions.CheckTimeout(time) : null;
    }

    /// <summary>Adds the functions that the extension always has; it runs once for each instance.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/"/></remarks>
    /// <example><code>protected override void AddBuiltInFunctions() => AddFunc("stand", ctx => "abc-50");</code></example>
    protected internal abstract void AddBuiltInFunctions();

    internal void Attach(string? schema)
    {
        var name = GetType().Name;
        if (name.Length > TypeSuffix.Length && name.EndsWith(TypeSuffix, StringComparison.Ordinal))
            name = name[..^TypeSuffix.Length];
        _owner = schema is null ? name : $"{name} (schema {schema})";
    }

    internal void Open(ExpressionOptions options, Action register)
    {
        var previous = _options;
        _options = options;
        try
        {
            register();
        }
        finally
        {
            _options = previous;
        }
    }

    internal void Register(string name, int? argumentCount, Func<ExpressionContext, IReadOnlyList<string>, string?> invoke)
    {
        if (_options is null)
            throw Errors.ExtensionNotAdded(GetType().Name);
        _options.Add(name, argumentCount, _owner, this, invoke);
    }
}

/// <summary>A set of functions that get their own context.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/extensions/#context"/></remarks>
/// <example><code>
/// public sealed class ContosoContext(ExpressionContext context) : ExpressionContext(context);
///
/// public sealed class ContosoExtension : ExpressionExtension&lt;ContosoContext&gt;
/// {
///     protected override ContosoContext CreateContext(ExpressionContext context) => new(context);
///
///     protected override void AddBuiltInFunctions() => AddFunc("stand", ctx => "abc-50");
/// }
/// </code></example>
public abstract class ExpressionExtension<TContext> : ExpressionExtension
{
    /// <summary>Makes the context for one call of a function.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/#context"/></remarks>
    /// <example><code>protected override ContosoContext CreateContext(ExpressionContext context) => new(context);</code></example>
    protected abstract TContext CreateContext(ExpressionContext context);

    /// <summary>Adds a function without arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/"/></remarks>
    /// <example><code>git.AddFunc("stand", ctx => ctx.Branch);</code></example>
    public ExpressionExtension<TContext> AddFunc(string name, Func<TContext, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, 0, (context, _) => func(context));
    }

    /// <summary>Adds a function with one argument.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/"/></remarks>
    /// <example><code>git.AddFunc("on", (ctx, stand) => $"{ctx.Branch}-{stand}");</code></example>
    public ExpressionExtension<TContext> AddFunc(string name, Func<TContext, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, 1, (context, arguments) => func(context, arguments[0]));
    }

    /// <summary>Adds a function with two arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/"/></remarks>
    /// <example><code>git.AddFunc("join", (ctx, left, right) => left + right);</code></example>
    public ExpressionExtension<TContext> AddFunc(string name, Func<TContext, string, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, 2, (context, arguments) => func(context, arguments[0], arguments[1]));
    }

    /// <summary>Adds a function with three arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/"/></remarks>
    /// <example><code>git.AddFunc("path", (ctx, a, b, c) => $"{a}/{b}/{c}");</code></example>
    public ExpressionExtension<TContext> AddFunc(string name, Func<TContext, string, string, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, 3, (context, arguments) => func(context, arguments[0], arguments[1], arguments[2]));
    }

    /// <summary>Adds a function with any number of arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/"/></remarks>
    /// <example><code>git.AddFuncAny("list", (ctx, items) => string.Join(',', items));</code></example>
    public ExpressionExtension<TContext> AddFuncAny(string name, Func<TContext, IReadOnlyList<string>, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, null, func);
    }

    private ExpressionExtension<TContext> Add(
        string name,
        int? argumentCount,
        Func<TContext, IReadOnlyList<string>, string?> func)
    {
        Register(name, argumentCount, (context, arguments) => func(CreateContext(context), arguments));
        return this;
    }
}
