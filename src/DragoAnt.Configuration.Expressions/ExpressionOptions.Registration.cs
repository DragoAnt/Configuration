using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions;

/// <content>How the package itself changes and reads the options.</content>
public sealed partial class ExpressionOptions
{
    internal bool IsLocal(string environmentName) =>
        ExpandsEverywhere || LocalEnvironments.Contains(environmentName);

    internal void Apply(Action<ExpressionOptions> configure)
    {
        var (contentRoot, commandTimeout, expandsEverywhere) = (ContentRoot, CommandTimeout, ExpandsEverywhere);
        var (loggerFactory, sectionName) = (LoggerFactory, _sectionName);
        var (usesPresets, presetKey) = (_usesPresets, _presetKey);
        var (textFormats, escapeFormats) = (TextFormats, EscapeFormats);
        var (mustBeLast, allowUnusedVars) = (MustBeLast, AllowUnusedVars);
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
            Defaults = new(Section, Registry.Variables);
        }
        catch
        {
            (ContentRoot, CommandTimeout, ExpandsEverywhere) = (contentRoot, commandTimeout, expandsEverywhere);
            (LoggerFactory, _sectionName) = (loggerFactory, sectionName);
            (_usesPresets, _presetKey) = (usesPresets, presetKey);
            (TextFormats, EscapeFormats) = (textFormats, escapeFormats);
            (MustBeLast, AllowUnusedVars) = (mustBeLast, allowUnusedVars);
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
