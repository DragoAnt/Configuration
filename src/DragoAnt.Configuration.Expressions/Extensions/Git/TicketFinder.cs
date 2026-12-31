using System.Text.RegularExpressions;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Finds the id of a task in the name of a branch or in the subject of a commit.</summary>
internal sealed class TicketFinder
{
    private const string TicketGroup = "ticket";
    private const string ProjectGroup = "project";

    private const string SegmentStart = "(?<![^/])";
    private const string SubjectStart = @"\A\[?";
    private const string End = @"(?![\p{L}\p{Nd}])";

    private const string Key = "(?<ticket>(?<project>[A-Za-z][A-Za-z0-9]*)-[0-9]+)" + End;
    private const string MarkedNumber = "(?:#|[Gg][Hh]-)(?<ticket>[0-9]+)" + End;
    private const string NumberAndName = @"(?<ticket>[0-9]+)-\p{L}";
    private const string Scope = @"[A-Za-z]+\((?:" + Key + @"|#?(?<ticket>[0-9]+))\)";

    private static readonly TimeSpan MatchLimit = TimeSpan.FromSeconds(1);

    private static readonly (TicketStyle Style, Regex Expression)[] BranchStyles =
    [
        (TicketStyle.Key, Create(SegmentStart + Key)),
        (TicketStyle.Number, Create($"{SegmentStart}(?:{MarkedNumber}|{NumberAndName})")),
        (TicketStyle.Scope, Create(SegmentStart + Scope)),
    ];

    // A subject is free text: a number needs its mark, and an id inside of it can belong to another task.
    private static readonly (TicketStyle Style, Regex Expression)[] SubjectStyles =
    [
        (TicketStyle.Key, Create(SubjectStart + Key)),
        (TicketStyle.Number, Create(SubjectStart + MarkedNumber)),
        (TicketStyle.Scope, Create(SubjectStart + Scope)),
    ];

    private readonly HashSet<string> _projects = new(StringComparer.OrdinalIgnoreCase);
    private Regex? _pattern;

    public TicketStyle Style { get; set; } = TicketStyle.Key;

    public bool ReadsCommit { get; set; }

    public IReadOnlyCollection<string> Projects
    {
        get => [.. _projects];
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            string[] projects = [.. value];
            if (Array.Find(projects, project => !IsProject(project)) is { } wrong)
                throw Errors.BadTicketProject(wrong);

            _projects.Clear();
            _projects.UnionWith(projects);
        }
    }

    public string? Pattern
    {
        get => _pattern?.ToString();
        set => _pattern = value is null ? null : CreatePattern(value);
    }

    /// <summary>Says that keys are looked for, but nobody said which ones are tickets.</summary>
    public bool MissesProjects => _pattern is null && Style.HasFlag(TicketStyle.Key) && _projects.Count == 0;

    public string? InBranch(string branch) => Find(BranchStyles, branch);

    public string? InSubject(string subject) => Find(SubjectStyles, subject);

    private static bool IsProject(string project) =>
        project.Length > 0 && char.IsAsciiLetter(project[0]) && project.All(char.IsAsciiLetterOrDigit);

    private static Regex Create(string expression) => new(expression, RegexOptions.CultureInvariant, MatchLimit);

    private static Regex CreatePattern(string pattern)
    {
        try
        {
            var expression = Create(pattern);
            if (expression.GetGroupNames().Contains(TicketGroup))
                return expression;
        }
        catch (ArgumentException)
        {
            // The same error: it shows the pattern and how to write it.
        }

        throw Errors.BadTicketPattern(pattern);
    }

    private string? Find((TicketStyle Style, Regex Expression)[] styles, string text)
    {
        if (_pattern is not null)
            return _pattern.Match(text).Groups[TicketGroup] is { Length: > 0 } ticket ? ticket.Value : null;

        foreach (var (style, expression) in styles)
        {
            if (!Style.HasFlag(style))
                continue;
            for (var match = expression.Match(text); match.Success; match = match.NextMatch())
            {
                if (match.Groups[ProjectGroup] is not { Success: true } project || IsAllowed(project.Value))
                    return match.Groups[TicketGroup].Value;
            }
        }

        return null;
    }

    // Without projects only a key in the brackets of a scope comes here.
    private bool IsAllowed(string project) => _projects.Count > 0
        ? _projects.Contains(project)
        : project.Length is >= 2 and <= 10 && project.All(char.IsAsciiLetter);
}
