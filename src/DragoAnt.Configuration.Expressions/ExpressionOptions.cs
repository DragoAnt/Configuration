using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Presets;
using DragoAnt.Configuration.Expressions.Registration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions;

/// <summary>The functions, formats and settings that replace expressions in configuration values.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/functions/"/></remarks>
/// <example><code>builder.AddConfigurationExpressions(o => o.AddFunc("stand", ctx => "abc-50"));</code></example>
public sealed class ExpressionOptions
{
    private string? _schema;

    /// <summary>The host environments where expressions are replaced; case is ignored.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/environments/"/></remarks>
    /// <example><code>o.LocalEnvironments.Add("Local");</code></example>
    public ISet<string> LocalEnvironments { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Development" };

    /// <summary>The folder that relative paths and repositories are found from.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/environments/#content-root"/></remarks>
    /// <example><code>o.ContentRoot = AppContext.BaseDirectory;</code></example>
    public string? ContentRoot { get; set; }

    /// <summary>The time a function has before its token is cancelled.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#timeout"/></remarks>
    /// <example><code>o.CommandTimeout = TimeSpan.FromMinutes(1);</code></example>
    public TimeSpan CommandTimeout { get; set => field = CheckTimeout(value); } = TimeSpan.FromSeconds(30);

    /// <summary>Where the log goes; without it the entries wait for the start of the host and go to its log.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/logging/"/></remarks>
    /// <example><code>o.LoggerFactory = LoggerFactory.Create(logging => logging.AddConsole());</code></example>
    public ILoggerFactory? LoggerFactory { get; set; }

    internal bool ExpandsEverywhere { get; private set; }

    internal string? PresetKey { get; private set; }

    internal FunctionRegistry Registry { get; } = new();

    /// <summary>Replaces expressions in every host environment, not only in the local ones.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/environments/"/></remarks>
    /// <example><code>o.ExpandEverywhere();</code></example>
    public ExpressionOptions ExpandEverywhere()
    {
        ExpandsEverywhere = true;
        return this;
    }

    /// <summary>Lays one section of <c>Presets</c> over the other values; the value of the key is its name.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/presets/"/></remarks>
    /// <example><code>o.UsePresets("Preset");</code></example>
    public ExpressionOptions UsePresets(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length == 0 || PresetSection.Contains(key))
            throw Errors.BadPresetKey(key);

        PresetKey = key;
        return this;
    }

    /// <summary>Adds a function without arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/"/></remarks>
    /// <example><code>o.AddFunc("stand", ctx => "abc-50");</code></example>
    public ExpressionOptions AddFunc(string name, Func<ExpressionContext, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, 0, (context, _) => func(context));
    }

    /// <summary>Adds a function with one argument.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/"/></remarks>
    /// <example><code>o.AddFunc("upper", (ctx, text) => text.ToUpperInvariant());</code></example>
    public ExpressionOptions AddFunc(string name, Func<ExpressionContext, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, 1, (context, arguments) => func(context, arguments[0]));
    }

    /// <summary>Adds a function with two arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/"/></remarks>
    /// <example><code>o.AddFunc("join", (ctx, left, right) => left + right);</code></example>
    public ExpressionOptions AddFunc(string name, Func<ExpressionContext, string, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, 2, (context, arguments) => func(context, arguments[0], arguments[1]));
    }

    /// <summary>Adds a function with three arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/"/></remarks>
    /// <example><code>o.AddFunc("path", (ctx, a, b, c) => $"{a}/{b}/{c}");</code></example>
    public ExpressionOptions AddFunc(string name, Func<ExpressionContext, string, string, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, 3, (context, arguments) => func(context, arguments[0], arguments[1], arguments[2]));
    }

    /// <summary>Adds a function with any number of arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/"/></remarks>
    /// <example><code>o.AddFuncAny("list", (ctx, items) => string.Join(',', items));</code></example>
    public ExpressionOptions AddFuncAny(string name, Func<ExpressionContext, IReadOnlyList<string>, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, null, func);
    }

    /// <summary>Adds a fallback for a function without arguments; it runs when the function has no value or fails.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/></remarks>
    /// <example><code>o.AddFallback("stand", ctx => "abc-50");</code></example>
    public ExpressionOptions AddFallback(string name, Func<ExpressionContext, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddDirectFallback(fallback, name, 0, (context, _) => fallback(context));
    }

    /// <summary>Adds a fallback for a function with one argument.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/></remarks>
    /// <example><code>o.AddFallback("upper", (ctx, text) => text);</code></example>
    public ExpressionOptions AddFallback(string name, Func<ExpressionContext, string, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddDirectFallback(fallback, name, 1, (context, arguments) => fallback(context, arguments[0]));
    }

    /// <summary>Adds a fallback for a function with two arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/></remarks>
    /// <example><code>o.AddFallback("join", (ctx, left, right) => left);</code></example>
    public ExpressionOptions AddFallback(string name, Func<ExpressionContext, string, string, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddDirectFallback(fallback, name, 2, (context, arguments) => fallback(context, arguments[0], arguments[1]));
    }

    /// <summary>Adds a fallback for a function with three arguments.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/></remarks>
    /// <example><code>o.AddFallback("path", (ctx, a, b, c) => $"{a}/{b}");</code></example>
    public ExpressionOptions AddFallback(string name, Func<ExpressionContext, string, string, string, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddDirectFallback(
            fallback,
            name,
            3,
            (context, arguments) => fallback(context, arguments[0], arguments[1], arguments[2]));
    }

    /// <summary>Adds a fallback that gets the arguments of its function, whatever their number is.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/></remarks>
    /// <example><code>o.AddFallbackAny("list", (ctx, items) => "");</code></example>
    public ExpressionOptions AddFallbackAny(string name, Func<ExpressionContext, IReadOnlyList<string>, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddDirectFallback(fallback, name, null, fallback);
    }

    /// <summary>Adds a format that makes a value safe for the text around it.</summary>
    /// <remarks>
    /// The format <c>conn</c> is right only when the expression is the whole value of a pair, as in <c>User ID=~{user | conn}</c>:
    /// <see href="https://dragoant.github.io/Configuration/formats/"/>
    /// </remarks>
    /// <example><code>o.AddFormat("xml", value => SecurityElement.Escape(value));</code></example>
    public ExpressionOptions AddFormat(string name, Func<string, string> format)
    {
        RequireWord(name);
        ArgumentNullException.ThrowIfNull(format);
        Registry.Scope(_ => Registry.AddFormat(name, format, Owner(nameof(AddFormat), format)));
        return this;
    }

    /// <summary>Adds the functions of an extension; a second call adds to the same instance.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/extensions/"/></remarks>
    /// <example><code>o.AddExtension&lt;GitExtension&gt;(git => git.AddFunc("stand", ctx => ctx.Branch));</code></example>
    public ExpressionOptions AddExtension<T>(Action<T>? configure = null)
        where T : ExpressionExtension, new()
    {
        Registry.Scope(_ =>
        {
            var added = Registry.FindExtension(typeof(T), _schema) as T;
            var extension = added ?? new T();
            extension.Open(this, () =>
            {
                if (added is null)
                {
                    extension.Attach(_schema);
                    Registry.AddExtension(typeof(T), _schema, extension);
                    extension.AddBuiltInFunctions();
                }

                configure?.Invoke(extension);
            });
        });
        return this;
    }

    /// <summary>Puts a schema before every function name that is added inside.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#schemas"/></remarks>
    /// <example><code>o.WithSchema("co", x => x.AddContoso());</code></example>
    public ExpressionOptions WithSchema(string schema, Action<ExpressionOptions> register)
    {
        RequireWord(schema);
        ArgumentNullException.ThrowIfNull(register);
        if (_schema is not null)
            throw Errors.SchemaInSchema(_schema, schema);

        Registry.Scope(start =>
        {
            _schema = schema;
            try
            {
                register(this);
                Registry.ChangeNames(start, name => $"{schema}:{name}");
            }
            finally
            {
                _schema = null;
            }
        });
        return this;
    }

    /// <summary>Changes one function name that is added inside.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/functions/#rename"/></remarks>
    /// <example><code>o.Rename("ticket-id", "jira-id", x => x.AddContoso());</code></example>
    public ExpressionOptions Rename(string name, string newName, Action<ExpressionOptions> register)
    {
        ArgumentNullException.ThrowIfNull(name);
        RequireFunctionName(newName);
        ArgumentNullException.ThrowIfNull(register);

        Registry.Scope(start =>
        {
            register(this);
            var inside = Registry.StagedNames(start);
            if (!inside.Contains(name))
                throw Errors.RenameUnknown(name, inside);
            Registry.ChangeNames(start, added => added == name ? newName : added);
        });
        return this;
    }

    internal bool IsLocal(string environmentName) =>
        ExpandsEverywhere || LocalEnvironments.Contains(environmentName);

    internal void Apply(Action<ExpressionOptions> configure)
    {
        var (contentRoot, commandTimeout, expandsEverywhere) = (ContentRoot, CommandTimeout, ExpandsEverywhere);
        var (loggerFactory, presetKey) = (LoggerFactory, PresetKey);
        string[] localEnvironments = [.. LocalEnvironments];
        var extensions = Registry.Extensions
            .Select(extension => (extension, extension.CommandTimeout, extension.FallbackOnFailure))
            .ToList();
        try
        {
            Registry.Scope(_ => configure(this));
        }
        catch
        {
            (ContentRoot, CommandTimeout, ExpandsEverywhere) = (contentRoot, commandTimeout, expandsEverywhere);
            (LoggerFactory, PresetKey) = (loggerFactory, presetKey);
            LocalEnvironments.Clear();
            LocalEnvironments.UnionWith(localEnvironments);
            foreach (var (extension, timeout, fallbackOnFailure) in extensions)
                (extension.CommandTimeout, extension.FallbackOnFailure) = (timeout, fallbackOnFailure);
            throw;
        }
    }

    internal static TimeSpan CheckTimeout(TimeSpan time) =>
        time > TimeSpan.Zero && time.TotalMilliseconds <= int.MaxValue ? time : throw Errors.BadTimeout();

    internal void Add(
        string name,
        int? argumentCount,
        string owner,
        object extensionKey,
        Func<ExpressionContext, IReadOnlyList<string>, string?> invoke)
    {
        RequireFunctionName(name);
        Registry.Scope(_ => Registry.Add(new(name, owner, argumentCount, extensionKey, invoke)));
    }

    internal void AddFallback(FallbackEntry entry)
    {
        RequireFunctionName(entry.Name);
        Registry.Scope(_ => Registry.AddFallback(entry));
    }

    private ExpressionOptions AddDirect(
        Delegate func,
        string name,
        int? argumentCount,
        Func<ExpressionContext, IReadOnlyList<string>, string?> invoke)
    {
        Add(name, argumentCount, Owner(nameof(AddFunc), func), new object(), invoke);
        return this;
    }

    private ExpressionOptions AddDirectFallback(
        Delegate fallback,
        string name,
        int? argumentCount,
        Func<ExpressionContext, IReadOnlyList<string>, string?> invoke)
    {
        AddFallback(new FallbackEntry(name, Owner(nameof(AddFallback), fallback), argumentCount, null, invoke));
        return this;
    }

    private static string Owner(string method, Delegate added) =>
        $"{method} in {added.Method.Module.Assembly.GetName().Name}";

    private static void RequireWord(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!Names.IsWord(name))
            throw Errors.BadName(name);
    }

    private static void RequireFunctionName(string name)
    {
        RequireWord(name);
        if (Names.IsReserved(name))
            throw Errors.ReservedName(name);
    }
}
