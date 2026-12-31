using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions;

/// <summary>A set of functions and formats that is added with one call; extend <see cref="ExpressionExtension{TContext}"/>.</summary>
/// <remarks>
/// It needs a constructor without parameters. There is one instance for each configuration, and one more for each schema:
/// <see href="https://dragoant.github.io/Configuration/extensions/#write-an-extension"/>
/// </remarks>
/// <example><code>o.AddExtension&lt;GitExtension&gt;();</code></example>
public abstract class ExpressionExtension
{
    private const string TypeSuffix = "Extension";

    private ExpressionOptions? _options;
    private string _owner = "";

    private protected ExpressionExtension()
    {
    }

    /// <summary>The time that one call of a function of this extension has; null by default, so the time of the options counts.</summary>
    /// <remarks>
    /// After a timeout the other functions of the extension are not called for the same time, and a value that comes later is not used.
    /// <see cref="Timeout.InfiniteTimeSpan"/> has no limit, for a function that waits for a person. Any other time of zero, less, or
    /// more than 24 days and 20 hours throws: <see href="https://dragoant.github.io/Configuration/functions/#timeout"/>
    /// </remarks>
    /// <example><code>o.AddExtension&lt;GitExtension&gt;(git => git.FunctionTimeout = TimeSpan.FromMinutes(1));</code></example>
    public TimeSpan? FunctionTimeout
    {
        get;
        set => field = value is { } time ? ExpressionOptions.CheckTimeout(time) : null;
    }

    /// <summary>Lets the text after <c>??</c> also replace a failure of a function of this extension; false by default.</summary>
    /// <remarks>
    /// With false, <c>??</c> counts only when the function has no value. A fallback after a failure stays until the application ends,
    /// and the log has a warning: <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>o.AddExtension&lt;OnePasswordExtension&gt;(op => op.FallbackOnFailure = true);</code></example>
    public bool FallbackOnFailure { get; set; }

    /// <summary>Says that the results of this extension are not secret, so the log shows them; false by default.</summary>
    /// <remarks>
    /// It also counts for functions that a project adds to the extension:
    /// <see href="https://dragoant.github.io/Configuration/logging/#results"/>
    /// </remarks>
    /// <example><code>protected override bool ShowsResults => true;</code></example>
    protected virtual bool ShowsResults => false;

    /// <summary>The section of the package in every application that adds this extension; null by default, so the extension does not choose.</summary>
    /// <remarks>
    /// A name that the application sets in <see cref="ExpressionOptions.SectionName"/> wins. Without one, two extensions with different
    /// names are an error: <see href="https://dragoant.github.io/Configuration/extensions/#choose-the-section"/>
    /// </remarks>
    /// <example><code>protected override string? SectionName => "ContosoExpressions";</code></example>
    protected virtual string? SectionName => null;

    internal bool HasPublicResults => ShowsResults;

    internal string? ChosenSection => SectionName;

    internal string Owner => _owner;

    private ExpressionOptions Options => _options ?? throw Errors.ExtensionNotAdded(GetType().Name);

    /// <summary>Adds the functions and formats that the extension always has.</summary>
    /// <remarks>
    /// It runs once for each instance and before the callback of <c>AddExtension</c>, so read a setting inside of the function and not here:
    /// <see href="https://dragoant.github.io/Configuration/extensions/#what-an-extension-can-change"/>
    /// </remarks>
    /// <example><code>protected override void AddBuiltIns() => AddFunc("stand", ctx => "abc-50");</code></example>
    protected internal abstract void AddBuiltIns();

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

    internal void Register(string name, int? argumentCount, Func<ExpressionContext, IReadOnlyList<string>, string?> invoke) =>
        Options.Add(name, argumentCount, _owner, this, invoke);

    internal void RegisterFallback(
        string name,
        int? argumentCount,
        Func<ExpressionContext, IReadOnlyList<string>, string?> invoke) =>
        Options.AddFallback(new FallbackEntry(name, _owner, argumentCount, this, invoke));

    internal void RegisterFormat(string name, Func<string, string> format) =>
        Options.AddFormat(new FormatEntry(name, _owner, this, format));

    internal void RegisterVariable(string name, string description, string? defaultValue) =>
        Options.AddVariable(new(name, description, defaultValue, _owner));
}

/// <summary>A set of functions that get their own context, and of formats.</summary>
/// <remarks>
/// Functions and formats can be added only in <c>AddBuiltIns</c> and in the callback of <c>AddExtension</c>:
/// <see href="https://dragoant.github.io/Configuration/extensions/#write-an-extension"/>
/// </remarks>
/// <example><code>
/// public sealed class ContosoContext(ExpressionContext context) : ExpressionContext(context);
///
/// public sealed class ContosoExtension : ExpressionExtension&lt;ContosoContext&gt;
/// {
///     protected override ContosoContext CreateContext(ExpressionContext context) => new(context);
///
///     protected override void AddBuiltIns() => AddFunc("stand", ctx => "abc-50");
/// }
/// </code></example>
public abstract class ExpressionExtension<TContext> : ExpressionExtension
    where TContext : ExpressionContext
{
    /// <summary>Makes the context, which is the first parameter of every function; it runs for each call of a function.</summary>
    /// <remarks>
    /// An exception here counts as a failure of the function:
    /// <see href="https://dragoant.github.io/Configuration/extensions/#context"/>
    /// </remarks>
    /// <example><code>protected override ContosoContext CreateContext(ExpressionContext context) => new(context);</code></example>
    protected abstract TContext CreateContext(ExpressionContext context);

    /// <summary>Adds a function without arguments: <c>~{name}</c>.</summary>
    /// <remarks>
    /// It runs once, and its result stays. Null means no value, so the fallback counts; an empty text is a value.
    /// A name that another function has is an error:
    /// <see href="https://dragoant.github.io/Configuration/extensions/#add-functions-to-an-extension"/>
    /// </remarks>
    /// <example><code>git.AddFunc("stand", ctx => ctx.Branch);</code></example>
    public ExpressionExtension<TContext> AddFunc(string name, Func<TContext, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, 0, (context, _) => func(context));
    }

    /// <summary>Adds a function with one argument: <c>~{name(a)}</c>.</summary>
    /// <remarks>
    /// It runs once for the same argument, and null means no value. An expression with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/extensions/#add-functions-to-an-extension"/>
    /// </remarks>
    /// <example><code>git.AddFunc("on", (ctx, stand) => $"{ctx.Branch}-{stand}");</code></example>
    public ExpressionExtension<TContext> AddFunc(string name, Func<TContext, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, 1, (context, arguments) => func(context, arguments[0]));
    }

    /// <summary>Adds a function with two arguments: <c>~{name(a, b)}</c>.</summary>
    /// <remarks>
    /// It runs once for the same arguments, and null means no value. An expression with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/extensions/#add-functions-to-an-extension"/>
    /// </remarks>
    /// <example><code>git.AddFunc("join", (ctx, left, right) => left + right);</code></example>
    public ExpressionExtension<TContext> AddFunc(string name, Func<TContext, string, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, 2, (context, arguments) => func(context, arguments[0], arguments[1]));
    }

    /// <summary>Adds a function with three arguments: <c>~{name(a, b, c)}</c>.</summary>
    /// <remarks>
    /// It runs once for the same arguments, and null means no value. An expression with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/extensions/#add-functions-to-an-extension"/>
    /// </remarks>
    /// <example><code>git.AddFunc("path", (ctx, a, b, c) => $"{a}/{b}/{c}");</code></example>
    public ExpressionExtension<TContext> AddFunc(string name, Func<TContext, string, string, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, 3, (context, arguments) => func(context, arguments[0], arguments[1], arguments[2]));
    }

    /// <summary>Adds a function that gets any number of arguments as a list, also none.</summary>
    /// <remarks>
    /// It runs once for the same arguments, and null means no value. It checks the number of its arguments itself:
    /// <see href="https://dragoant.github.io/Configuration/extensions/#add-functions-to-an-extension"/>
    /// </remarks>
    /// <example><code>git.AddFuncAny("list", (ctx, items) => string.Join(',', items));</code></example>
    public ExpressionExtension<TContext> AddFuncAny(string name, Func<TContext, IReadOnlyList<string>, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return Add(name, null, func);
    }

    /// <summary>Adds a fallback for a function of this extension without arguments; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It counts before the text after <c>??</c>, and null means that it has no value either. Each function has at most one.
    /// A function that does not belong to this extension is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>git.AddFallback("stand", ctx => "abc-50");</code></example>
    public ExpressionExtension<TContext> AddFallback(string name, Func<TContext, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddFallback(name, 0, (context, _) => fallback(context));
    }

    /// <summary>Adds a fallback for a function of this extension with one argument; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It gets the argument of the function. A function with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>git.AddFallback("on", (ctx, stand) => stand);</code></example>
    public ExpressionExtension<TContext> AddFallback(string name, Func<TContext, string, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddFallback(name, 1, (context, arguments) => fallback(context, arguments[0]));
    }

    /// <summary>Adds a fallback for a function of this extension with two arguments; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It gets the arguments of the function. A function with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>git.AddFallback("join", (ctx, left, right) => left);</code></example>
    public ExpressionExtension<TContext> AddFallback(string name, Func<TContext, string, string, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddFallback(name, 2, (context, arguments) => fallback(context, arguments[0], arguments[1]));
    }

    /// <summary>Adds a fallback for a function of this extension with three arguments; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It gets the arguments of the function. A function with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>git.AddFallback("path", (ctx, a, b, c) => $"{a}/{b}");</code></example>
    public ExpressionExtension<TContext> AddFallback(string name, Func<TContext, string, string, string, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddFallback(name, 3, (context, arguments) => fallback(context, arguments[0], arguments[1], arguments[2]));
    }

    /// <summary>Adds a fallback for a function of this extension with any number of arguments; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It gets the arguments of the function as a list, whatever their number is:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>git.AddFallbackAny("list", (ctx, items) => "");</code></example>
    public ExpressionExtension<TContext> AddFallbackAny(string name, Func<TContext, IReadOnlyList<string>, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddFallback(name, null, fallback);
    }

    /// <summary>Adds a format for all values, not only for the functions of this extension: <c>~{user | name}</c>.</summary>
    /// <remarks>
    /// It gets only the value, without the context. Without a value it does not run, and null as its result counts as an empty text.
    /// A name that another format has is an error; <c>WithSchema</c> does not change the name, <c>Rename</c> does:
    /// <see href="https://dragoant.github.io/Configuration/formats/#formats-of-an-extension"/>
    /// </remarks>
    /// <example><code>contoso.AddFormat("db-name", value => value.Replace('-', '_'));</code></example>
    public ExpressionExtension<TContext> AddFormat(string name, Func<string, string> format)
    {
        ArgumentNullException.ThrowIfNull(format);
        RegisterFormat(name, format);
        return this;
    }

    /// <summary>Declares a variable that code of this extension reads, so that the check of the names knows it.</summary>
    /// <remarks>
    /// It is the same as <see cref="ExpressionOptions.AddVar"/>. A second declaration of the same name is an error, also in another extension:
    /// <see href="https://dragoant.github.io/Configuration/extensions/#declare-a-variable"/>
    /// </remarks>
    /// <example><code>contoso.AddVar("Region", "the region of the stand", "eu");</code></example>
    public ExpressionExtension<TContext> AddVar(string name, string description, string? defaultValue = null)
    {
        RegisterVariable(name, description, defaultValue);
        return this;
    }

    private ExpressionExtension<TContext> Add(
        string name,
        int? argumentCount,
        Func<TContext, IReadOnlyList<string>, string?> func)
    {
        Register(name, argumentCount, (context, arguments) => func(CreateContext(context), arguments));
        return this;
    }

    private ExpressionExtension<TContext> AddFallback(
        string name,
        int? argumentCount,
        Func<TContext, IReadOnlyList<string>, string?> fallback)
    {
        RegisterFallback(name, argumentCount, (context, arguments) => fallback(CreateContext(context), arguments));
        return this;
    }
}
