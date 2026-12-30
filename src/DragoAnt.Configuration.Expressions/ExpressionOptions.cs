using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Registration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions;

/// <summary>The functions, formats and settings that replace expressions in configuration values.</summary>
/// <remarks>
/// Names are compared at the end of the call that adds the expressions, so the order of the lines does not matter.
/// When the call throws, nothing of it is added:
/// <see href="https://dragoant.github.io/Configuration/functions/#add-a-function"/>
/// </remarks>
/// <example><code>builder.AddConfigurationExpressions(o => o.AddFunc("stand", ctx => "abc-50"));</code></example>
public sealed class ExpressionOptions
{
    private string? _schema;
    private string? _sectionName;
    private string? _presetKey;
    private bool _usesPresets;
    private volatile bool _isApplying;

    /// <summary>Makes options that have only the standard formats; <c>AddConfigurationExpressions</c> does it for you.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/host/#what-the-call-does"/></remarks>
    /// <example><code>var o = new ExpressionOptions();</code></example>
    public ExpressionOptions()
    {
        AddExtension<EscapeFormatsExtension>();
        AddExtension<TextFormatsExtension>();
    }

    /// <summary>The host environments where expressions are replaced: only <c>Development</c> by default.</summary>
    /// <remarks>
    /// Upper and lower case do not matter. In every other environment an expression is an error. Without a host the list does not count:
    /// <see href="https://dragoant.github.io/Configuration/environments/#add-a-local-environment"/>
    /// </remarks>
    /// <example><code>o.LocalEnvironments.Add("Local");</code></example>
    public ISet<string> LocalEnvironments { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Development" };

    /// <summary>The folder where the git repository and relative paths are looked for, and where commands run.</summary>
    /// <remarks>
    /// On a host it is the content root of the host by default. Without a host it is null, and a function that needs it fails.
    /// It must be an absolute path: <see href="https://dragoant.github.io/Configuration/environments/#content-root"/>
    /// </remarks>
    /// <example><code>o.ContentRoot = AppContext.BaseDirectory;</code></example>
    public string? ContentRoot { get; set; }

    /// <summary>The time that one call of a function has before its token is cancelled: 30 seconds by default.</summary>
    /// <remarks>
    /// A failure is kept for the same time, then the next read tries again. An extension can have its own time.
    /// Zero, less, or more than 24 days throws: <see href="https://dragoant.github.io/Configuration/functions/#timeout"/>
    /// </remarks>
    /// <example><code>o.CommandTimeout = TimeSpan.FromMinutes(1);</code></example>
    public TimeSpan CommandTimeout { get; set => field = CheckTimeout(value); } = TimeSpan.FromSeconds(30);

    /// <summary>Where the log goes; null by default.</summary>
    /// <remarks>
    /// With null, the entries wait for the start of the host and go to its log; without a host they stay in memory.
    /// A factory that is set here wins over the host: <see href="https://dragoant.github.io/Configuration/logging/#without-a-host"/>
    /// </remarks>
    /// <example><code>o.LoggerFactory = LoggerFactory.Create(logging => logging.AddConsole());</code></example>
    public ILoggerFactory? LoggerFactory { get; set; }

    /// <summary>
    /// Has the standard formats <c>lower</c>, <c>upper</c>, <c>slug</c>, <c>trim</c>, <c>base64</c> and <c>unbase64</c>;
    /// true by default.
    /// </summary>
    /// <remarks>
    /// With false, your own format can have one of these names, and a value that uses a missing one is an error.
    /// The order of the lines does not matter. A second call of <c>AddConfigurationExpressions</c> can change it, for all values:
    /// <see href="https://dragoant.github.io/Configuration/formats/#switch-the-standard-formats-off"/>
    /// </remarks>
    /// <example><code>o.TextFormats = false;</code></example>
    public bool TextFormats
    {
        get => Group<TextFormatsExtension>().IsOn;
        set => Group<TextFormatsExtension>().IsOn = value;
    }

    /// <summary>Has the standard formats <c>conn</c>, <c>json</c> and <c>url</c>; true by default.</summary>
    /// <remarks>
    /// With false, nothing protects the text around a value: a <c>;</c> in a password can change a connection string.
    /// The order of the lines does not matter. A second call of <c>AddConfigurationExpressions</c> can change it, for all values:
    /// <see href="https://dragoant.github.io/Configuration/formats/#switch-the-standard-formats-off"/>
    /// </remarks>
    /// <example><code>o.EscapeFormats = false;</code></example>
    public bool EscapeFormats
    {
        get => Group<EscapeFormatsExtension>().IsOn;
        set => Group<EscapeFormatsExtension>().IsOn = value;
    }

    /// <summary>Makes a source that was added after the expressions an error, also when it has only plain values; false by default.</summary>
    /// <remarks>
    /// The error names each later source, and so does one line in the log. A second call after the source makes it right again.
    /// Tests that add values last need it off, or a second call:
    /// <see href="https://dragoant.github.io/Configuration/builder/#must-be-last"/>
    /// </remarks>
    /// <example><code>o.MustBeLast = true;</code></example>
    public bool MustBeLast { get; set; }

    /// <summary>The section with everything that the package reads: <c>ConfigurationExpressions</c> by default.</summary>
    /// <remarks>
    /// It has the variables, the presets, the choice of a preset and the branch. A name with <c>:</c> is a section inside of another one.
    /// A name that is set here wins over the name of an extension. An empty name, or a name with an empty part, throws:
    /// <see href="https://dragoant.github.io/Configuration/syntax/#the-section-of-the-package"/>
    /// </remarks>
    /// <example><code>o.SectionName = "ContosoExpressions";</code></example>
    public string SectionName
    {
        get => SectionChoice.NameOf(_sectionName, Registry);
        set => _sectionName = SectionChoice.Check(value);
    }

    // The callback of a second call can read the configuration, and this call is the one that makes the order right.
    internal bool ChecksOrder => MustBeLast && !_isApplying;

    internal bool ExpandsEverywhere { get; private set; }

    internal string? PresetKey => _usesPresets ? _presetKey ?? Section.Preset : null;

    /// <summary>The section that counts since the last call that added expressions.</summary>
    internal PackageSection Section { get; private set; } = new(PackageSection.DefaultName);

    internal FunctionRegistry Registry { get; } = new();

    /// <summary>Replaces expressions in every host environment, not only in the local ones.</summary>
    /// <remarks>
    /// Then everybody who can write a configuration source can run your functions, also in production. It cannot be undone by a later call:
    /// <see href="https://dragoant.github.io/Configuration/environments/#add-a-local-environment"/>
    /// </remarks>
    /// <example><code>o.ExpandEverywhere();</code></example>
    public ExpressionOptions ExpandEverywhere()
    {
        ExpandsEverywhere = true;
        return this;
    }

    /// <summary>Lays one preset over the other values; the key <c>Preset</c> in the section of the package has its name.</summary>
    /// <remarks>
    /// By default this is the key <c>ConfigurationExpressions:Preset</c>, and it follows <see cref="SectionName"/>.
    /// Without a value for the key no preset counts, and a name that no preset has is an error. Of two calls the last one counts:
    /// <see href="https://dragoant.github.io/Configuration/presets/#who-wins"/>
    /// </remarks>
    /// <example><code>o.UsePresets();</code></example>
    public ExpressionOptions UsePresets()
    {
        (_usesPresets, _presetKey) = (true, null);
        return this;
    }

    /// <summary>Lays one preset over the other values; the value of <paramref name="key"/> is its name.</summary>
    /// <remarks>
    /// Without a value for the key no preset counts, and a name that no preset has is an error. Of two calls the last one counts.
    /// An empty key, or a key inside of the section with the presets, throws:
    /// <see href="https://dragoant.github.io/Configuration/presets/#another-key"/>
    /// </remarks>
    /// <example><code>o.UsePresets("Contoso:Stage");</code></example>
    public ExpressionOptions UsePresets(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length == 0)
            throw Errors.BadPresetKey(key, new PackageSection(SectionName).Presets.Path);

        (_usesPresets, _presetKey) = (true, key);
        return this;
    }

    /// <summary>Adds a function without arguments: <c>~{name}</c>.</summary>
    /// <remarks>
    /// It runs once, and its result stays. Null means no value, so the fallback counts; an empty text is a value.
    /// A name that another function has is an error: <see href="https://dragoant.github.io/Configuration/functions/#add-a-function"/>
    /// </remarks>
    /// <example><code>o.AddFunc("stand", ctx => "abc-50");</code></example>
    public ExpressionOptions AddFunc(string name, Func<ExpressionContext, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, 0, (context, _) => func(context));
    }

    /// <summary>Adds a function with one argument: <c>~{name(a)}</c>.</summary>
    /// <remarks>
    /// It runs once for the same argument, and null means no value. An expression with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#add-a-function"/>
    /// </remarks>
    /// <example><code>o.AddFunc("queue", (ctx, name) => $"{name}-abc-50");</code></example>
    public ExpressionOptions AddFunc(string name, Func<ExpressionContext, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, 1, (context, arguments) => func(context, arguments[0]));
    }

    /// <summary>Adds a function with two arguments: <c>~{name(a, b)}</c>.</summary>
    /// <remarks>
    /// It runs once for the same arguments, and null means no value. An expression with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#add-a-function"/>
    /// </remarks>
    /// <example><code>o.AddFunc("join", (ctx, left, right) => left + right);</code></example>
    public ExpressionOptions AddFunc(string name, Func<ExpressionContext, string, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, 2, (context, arguments) => func(context, arguments[0], arguments[1]));
    }

    /// <summary>Adds a function with three arguments: <c>~{name(a, b, c)}</c>.</summary>
    /// <remarks>
    /// It runs once for the same arguments, and null means no value. An expression with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#add-a-function"/>
    /// </remarks>
    /// <example><code>o.AddFunc("path", (ctx, a, b, c) => $"{a}/{b}/{c}");</code></example>
    public ExpressionOptions AddFunc(string name, Func<ExpressionContext, string, string, string, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, 3, (context, arguments) => func(context, arguments[0], arguments[1], arguments[2]));
    }

    /// <summary>Adds a function that gets any number of arguments as a list, also none.</summary>
    /// <remarks>
    /// It runs once for the same arguments, and null means no value. It checks the number of its arguments itself:
    /// <see href="https://dragoant.github.io/Configuration/functions/#add-a-function"/>
    /// </remarks>
    /// <example><code>o.AddFuncAny("list", (ctx, items) => string.Join(',', items));</code></example>
    public ExpressionOptions AddFuncAny(string name, Func<ExpressionContext, IReadOnlyList<string>, string?> func)
    {
        ArgumentNullException.ThrowIfNull(func);
        return AddDirect(func, name, null, func);
    }

    /// <summary>Adds a fallback for a function without arguments; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It counts before the text after <c>??</c>, and null means that it has no value either. Each function has at most one.
    /// A name without a function, or with a function of an extension, is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>o.AddFallback("stand", ctx => "abc-50");</code></example>
    public ExpressionOptions AddFallback(string name, Func<ExpressionContext, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddDirectFallback(fallback, name, 0, (context, _) => fallback(context));
    }

    /// <summary>Adds a fallback for a function with one argument; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It gets the argument of the function. A function with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>o.AddFallback("queue", (ctx, name) => name);</code></example>
    public ExpressionOptions AddFallback(string name, Func<ExpressionContext, string, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddDirectFallback(fallback, name, 1, (context, arguments) => fallback(context, arguments[0]));
    }

    /// <summary>Adds a fallback for a function with two arguments; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It gets the arguments of the function. A function with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>o.AddFallback("join", (ctx, left, right) => left);</code></example>
    public ExpressionOptions AddFallback(string name, Func<ExpressionContext, string, string, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddDirectFallback(fallback, name, 2, (context, arguments) => fallback(context, arguments[0], arguments[1]));
    }

    /// <summary>Adds a fallback for a function with three arguments; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It gets the arguments of the function. A function with another number of arguments is an error:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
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

    /// <summary>Adds a fallback for a function with any number of arguments; it runs when the function has no value or fails.</summary>
    /// <remarks>
    /// It gets the arguments of the function as a list, whatever their number is:
    /// <see href="https://dragoant.github.io/Configuration/functions/#fallbacks"/>
    /// </remarks>
    /// <example><code>o.AddFallbackAny("list", (ctx, items) => "");</code></example>
    public ExpressionOptions AddFallbackAny(string name, Func<ExpressionContext, IReadOnlyList<string>, string?> fallback)
    {
        ArgumentNullException.ThrowIfNull(fallback);
        return AddDirectFallback(fallback, name, null, fallback);
    }

    /// <summary>Adds a format that changes a value before it goes into the text around it: <c>~{user | name}</c>.</summary>
    /// <remarks>
    /// Without a value it does not run, and null as its result counts as an empty text. <see cref="WithSchema"/> does not change its name.
    /// A name that another format has is an error; for the name of a standard format switch its group off, such as <see cref="TextFormats"/>:
    /// <see href="https://dragoant.github.io/Configuration/formats/#your-own-format"/>
    /// </remarks>
    /// <example><code>o.AddFormat("xml", value => SecurityElement.Escape(value));</code></example>
    public ExpressionOptions AddFormat(string name, Func<string, string> format)
    {
        ArgumentNullException.ThrowIfNull(format);
        AddFormat(new FormatEntry(name, Owner(nameof(AddFormat), format), null, format));
        return this;
    }

    /// <summary>Adds the functions and formats of an extension; <paramref name="configure"/> changes its settings and adds more.</summary>
    /// <remarks>
    /// A second call uses the same instance and does not add the built-in functions again. Inside <see cref="WithSchema"/> the extension has
    /// its own instance: <see href="https://dragoant.github.io/Configuration/extensions/#add-functions-to-an-extension"/>
    /// </remarks>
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

    /// <summary>Puts a schema before every function name that is added inside: <c>~{co:stand}</c>.</summary>
    /// <remarks>
    /// The functions have only the long name, and their fallbacks follow them. A format keeps its name.
    /// A schema inside of a schema is an error: <see href="https://dragoant.github.io/Configuration/functions/#schemas"/>
    /// </remarks>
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
                Registry.AddSchema(start, schema);
            }
            finally
            {
                _schema = null;
            }
        });
        return this;
    }

    /// <summary>Changes one name that is added inside, of a function with its fallback or of a format.</summary>
    /// <remarks>
    /// When a function and a format inside have this name, both change. A name that is not added inside is an error that lists the names:
    /// <see href="https://dragoant.github.io/Configuration/functions/#rename"/>
    /// </remarks>
    /// <example><code>o.Rename("ticket-id", "jira-id", x => x.AddContoso());</code></example>
    public ExpressionOptions Rename(string name, string newName, Action<ExpressionOptions> register)
    {
        ArgumentNullException.ThrowIfNull(name);
        RequireFunctionName(newName);
        ArgumentNullException.ThrowIfNull(register);

        Registry.Scope(start =>
        {
            register(this);
            Registry.Rename(start, name, newName);
        });
        return this;
    }

    internal bool IsLocal(string environmentName) =>
        ExpandsEverywhere || LocalEnvironments.Contains(environmentName);

    internal void Apply(Action<ExpressionOptions> configure)
    {
        var (contentRoot, commandTimeout, expandsEverywhere) = (ContentRoot, CommandTimeout, ExpandsEverywhere);
        var (loggerFactory, sectionName) = (LoggerFactory, _sectionName);
        var (usesPresets, presetKey) = (_usesPresets, _presetKey);
        var (textFormats, escapeFormats, mustBeLast) = (TextFormats, EscapeFormats, MustBeLast);
        string[] localEnvironments = [.. LocalEnvironments];
        var extensions = Registry.Extensions
            .Select(extension => (extension, extension.CommandTimeout, extension.FallbackOnFailure))
            .ToList();
        _isApplying = true;
        try
        {
            PackageSection? section = null;
            Registry.Scope(_ =>
            {
                configure(this);
                section = SectionChoice.Choose(_sectionName, Registry, _presetKey);
            });
            Section = section!;
        }
        catch
        {
            (ContentRoot, CommandTimeout, ExpandsEverywhere) = (contentRoot, commandTimeout, expandsEverywhere);
            (LoggerFactory, _sectionName) = (loggerFactory, sectionName);
            (_usesPresets, _presetKey) = (usesPresets, presetKey);
            (TextFormats, EscapeFormats, MustBeLast) = (textFormats, escapeFormats, mustBeLast);
            LocalEnvironments.Clear();
            LocalEnvironments.UnionWith(localEnvironments);
            foreach (var (extension, timeout, fallbackOnFailure) in extensions)
                (extension.CommandTimeout, extension.FallbackOnFailure) = (timeout, fallbackOnFailure);
            throw;
        }
        finally
        {
            _isApplying = false;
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

    internal void AddFormat(FormatEntry entry)
    {
        RequireWord(entry.Name);
        Registry.Scope(_ => Registry.AddFormat(entry));
    }

    private T Group<T>()
        where T : BuiltInFormats => (T)Registry.FindExtension(typeof(T), null)!;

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
        if (!Names.IsValid(name))
            throw Errors.BadName(name);
    }

    private static void RequireFunctionName(string name)
    {
        RequireWord(name);
        if (Names.IsReserved(name))
            throw Errors.ReservedName(name);
    }
}
