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
/// <example><code>builder.Configuration.AddExpressions(o => o.AddFunc("stand", ctx => "abc-50")); // must be last</code></example>
public sealed partial class ExpressionOptions
{
    private string? _schema;
    private string? _sectionName;
    private string? _presetKey;
    private bool _usesPresets;
    private volatile bool _isApplying;

    internal ExpressionOptions()
    {
        AddExtension<EscapeFormatsExtension>();
        AddExtension<TextFormatsExtension>();
    }

    /// <summary>The environments where expressions are replaced: only <c>Development</c> by default.</summary>
    /// <remarks>
    /// Upper and lower case do not matter. In every other environment an expression is an error. With an <see cref="ExpressionMode"/> in the
    /// call the list does not count:
    /// <see href="https://dragoant.github.io/Configuration/environments/#add-a-local-environment"/>
    /// </remarks>
    /// <example><code>o.LocalEnvironments.Add("Local");</code></example>
    public ISet<string> LocalEnvironments { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Development" };

    /// <summary>The name of the environment; null by default, so <c>AddExpressions</c> finds it.</summary>
    /// <remarks>
    /// Set it when the program changes the environment or the sources of its host. It wins over what is found, but in a call of
    /// <c>AddConfigurationExpressions</c> the environment of the host must be local too. With an <see cref="ExpressionMode"/> in the call it
    /// does not count: <see href="https://dragoant.github.io/Configuration/environments/#say-the-environment-yourself"/>
    /// </remarks>
    /// <example><code>builder.Configuration.AddExpressions(o => o.EnvironmentName = builder.Environment.EnvironmentName);</code></example>
    public string? EnvironmentName { get; set; }

    /// <summary>The folder where the git repository and relative paths are looked for, and where commands run.</summary>
    /// <remarks>
    /// By default it is the content root of the host. Without a host it is the base path of the configuration builder, or the current folder.
    /// With an <see cref="ExpressionMode"/> in the call it is null, and a function that needs it fails. It must be an absolute path: <see href="https://dragoant.github.io/Configuration/environments/#content-root"/>
    /// </remarks>
    /// <example><code>o.ContentRoot = AppContext.BaseDirectory;</code></example>
    public string? ContentRoot { get; set; }

    /// <summary>The time that one call of a function has before its token is cancelled: 30 seconds by default.</summary>
    /// <remarks>
    /// A failure is kept for the same time, then the next read tries again, and a value that comes after the time is not used. An extension
    /// can have its own time. <see cref="Timeout.InfiniteTimeSpan"/> has no limit, for a function that waits for a person. Any other time
    /// of zero, less, or more than 24 days and 20 hours throws: <see href="https://dragoant.github.io/Configuration/functions/#timeout"/>
    /// </remarks>
    /// <example><code>o.FunctionTimeout = TimeSpan.FromMinutes(1);</code></example>
    public TimeSpan FunctionTimeout { get; set => field = CheckTimeout(value); } = DefaultTimeout;

    /// <summary>Where the log goes; null by default.</summary>
    /// <remarks>
    /// <c>AddExpressions</c> does not know the log of the host, so set a factory to see the warnings; with null the entries wait in memory.
    /// After a call of <c>AddConfigurationExpressions</c> on the host builder they go to the log of the host at its start. A factory that is
    /// set here wins over the host: <see href="https://dragoant.github.io/Configuration/logging/#set-the-log-yourself"/>
    /// </remarks>
    /// <example><code>o.LoggerFactory = LoggerFactory.Create(logging => logging.AddConsole());</code></example>
    public ILoggerFactory? LoggerFactory { get; set; }

    /// <summary>
    /// Has the standard formats <c>lower</c>, <c>upper</c>, <c>slug</c>, <c>trim</c>, <c>base64</c> and <c>unbase64</c>;
    /// true by default.
    /// </summary>
    /// <remarks>
    /// With false, your own format can have one of these names, and a value that uses a missing one is an error.
    /// The order of the lines does not matter. A second call of <c>AddExpressions</c> can change it, for all values:
    /// <see href="https://dragoant.github.io/Configuration/formats/#switch-the-standard-formats-off"/>
    /// </remarks>
    /// <example><code>o.UseTextFormats = false;</code></example>
    public bool UseTextFormats
    {
        get => Group<TextFormatsExtension>().IsOn;
        set => Group<TextFormatsExtension>().IsOn = value;
    }

    /// <summary>Has the standard formats <c>conn</c>, <c>json</c> and <c>url</c>; true by default.</summary>
    /// <remarks>
    /// With false, nothing protects the text around a value: a <c>;</c> in a password can change a connection string.
    /// The order of the lines does not matter. A second call of <c>AddExpressions</c> can change it, for all values:
    /// <see href="https://dragoant.github.io/Configuration/formats/#switch-the-standard-formats-off"/>
    /// </remarks>
    /// <example><code>o.UseEscapeFormats = false;</code></example>
    public bool UseEscapeFormats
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

    /// <summary>Allows variables that no expression uses and nobody declared; false by default, so each of them is an error.</summary>
    /// <remarks>
    /// Set it when several applications share one <c>secrets.json</c>. An unknown key directly in the section of the package stays an error:
    /// <see href="https://dragoant.github.io/Configuration/variables/#check-of-the-names"/>
    /// </remarks>
    /// <example><code>o.AllowUnusedVars = true;</code></example>
    public bool AllowUnusedVars { get; set; }

    /// <summary>The section with everything that the package reads: <c>ConfigurationExpressions</c> by default.</summary>
    /// <remarks>
    /// It has the variables, the presets, the choice of a preset and the branch. A name with <c>:</c> is a section inside of another one.
    /// A name that is set here wins over the name of an extension. An empty name, or a name with an empty part, throws:
    /// <see href="https://dragoant.github.io/Configuration/variables/#the-section-of-the-package"/>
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

    /// <summary>The defaults of the variables since the last call that added expressions.</summary>
    internal VariableDefaults Defaults { get; private set; } = new(new(PackageSection.DefaultName), []);

    internal FunctionRegistry Registry { get; } = new();

    /// <summary>Replaces expressions in every environment, not only in the local ones.</summary>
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
    /// An empty key throws here. A key inside of the section with the presets throws at the end of the call that adds the expressions:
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
    /// A name that another format has is an error; for the name of a standard format switch its group off, such as <see cref="UseTextFormats"/>:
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
                    extension.AddBuiltIns();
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

    /// <summary>Declares a variable that code reads, so that the check of the names knows it.</summary>
    /// <remarks>
    /// The value is in the section <c>Vars</c> of the package. The default counts when no source has the variable, also for <c>~{var(...)}</c>.
    /// The description is shown when the value is missing. A name with <c>:</c> is allowed, <see cref="WithSchema"/> does not change it,
    /// and a second declaration of the same name is an error:
    /// <see href="https://dragoant.github.io/Configuration/variables/#declare-a-variable"/>
    /// </remarks>
    /// <example><code>o.AddVar("Db:Host", "the server of the database", "localhost");</code></example>
    public ExpressionOptions AddVar(string name, string description, string? defaultValue = null)
    {
        AddVariable(new(name, description, defaultValue, nameof(AddVar)));
        return this;
    }
}
