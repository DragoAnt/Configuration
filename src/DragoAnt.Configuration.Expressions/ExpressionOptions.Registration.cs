using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions;

/// <content>How the package itself changes and reads the options.</content>
public sealed partial class ExpressionOptions
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The content root that a call without a host has found; a later call on the host knows it better.</summary>
    internal string? FoundContentRoot { get; private set; }

    /// <summary>The mode in these environments: an expression is replaced only when all of them are local.</summary>
    internal EvaluationSettings SettingsOf(IReadOnlyList<string> environments)
    {
        var strictest = environments.FirstOrDefault(name => !ExpandsEverywhere && !LocalEnvironments.Contains(name));
        return new(strictest is null ? ExpressionMode.Expand : ExpressionMode.Reject, strictest ?? environments[0])
        {
            Environments = environments,
        };
    }

    internal void UseFoundContentRoot(string path)
    {
        FoundContentRoot = path;
        ContentRoot ??= path;
    }

    internal void UseContentRootOfHost(string path)
    {
        if (ContentRoot is null || ReferenceEquals(ContentRoot, FoundContentRoot))
            ContentRoot = path;
    }

    internal void Apply(Action<ExpressionOptions> configure)
    {
        var (contentRoot, functionTimeout, expandsEverywhere) = (ContentRoot, FunctionTimeout, ExpandsEverywhere);
        var (loggerFactory, sectionName) = (LoggerFactory, _sectionName);
        var (usesPresets, presetKey) = (_usesPresets, _presetKey);
        var (textFormats, escapeFormats) = (UseTextFormats, UseEscapeFormats);
        var (mustBeLast, allowUnusedVars) = (MustBeLast, AllowUnusedVars);
        string[] localEnvironments = [.. LocalEnvironments];
        var extensions = new ExtensionSettings(Registry.Extensions);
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
            Defaults = new(Section, Registry.Variables);
        }
        catch
        {
            (ContentRoot, FunctionTimeout, ExpandsEverywhere) = (contentRoot, functionTimeout, expandsEverywhere);
            (LoggerFactory, _sectionName) = (loggerFactory, sectionName);
            (_usesPresets, _presetKey) = (usesPresets, presetKey);
            (UseTextFormats, UseEscapeFormats) = (textFormats, escapeFormats);
            (MustBeLast, AllowUnusedVars) = (mustBeLast, allowUnusedVars);
            LocalEnvironments.Clear();
            LocalEnvironments.UnionWith(localEnvironments);
            extensions.Restore();
            throw;
        }
        finally
        {
            _isApplying = false;
        }
    }

    internal static TimeSpan CheckTimeout(TimeSpan time) =>
        time == Timeout.InfiniteTimeSpan || (time > TimeSpan.Zero && time.TotalMilliseconds <= int.MaxValue)
            ? time
            : throw Errors.BadTimeout();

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

    internal void AddVariable(VariableEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry.Name, "name");
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Description, "description");
        if (!PackageSection.IsValid(entry.Name))
            throw Errors.BadVariableName(entry.Name);

        Registry.Scope(_ => Registry.AddVariable(entry));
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
