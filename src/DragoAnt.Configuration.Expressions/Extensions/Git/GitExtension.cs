using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads the branch, the ticket and the worktree of the git repository that has the content root.</summary>
/// <remarks>
/// The repository is read once, so restart the application after you switch the branch. The log shows the results:
/// <see href="https://dragoant.github.io/Configuration/git/#branch"/>
/// </remarks>
/// <example><code>o.AddExtension&lt;GitExtension&gt;(git => git.AddFunc("stand", ctx => ctx.Branch?.Replace('/', '-')));</code></example>
public sealed class GitExtension : ExpressionExtension<GitContext>
{
    private readonly GitCheckout _checkout = new();
    private readonly TicketFinder _tickets = new();

    /// <summary>The ways to write a ticket that <c>~{ticket}</c> accepts; <see cref="TicketStyle.Key"/> by default.</summary>
    /// <remarks>
    /// Several styles are joined with <c>|</c>. <see cref="TicketStyle.Key"/> also needs <see cref="TicketProjects"/>, and a
    /// <see cref="TicketPattern"/> wins over all styles:
    /// <see href="https://dragoant.github.io/Configuration/git/#ticket"/>
    /// </remarks>
    /// <example><code>git.TicketStyles = TicketStyle.Key | TicketStyle.Number;</code></example>
    public TicketStyle TicketStyles
    {
        get => _tickets.Style;
        set => _tickets.Style = value;
    }

    /// <summary>The projects whose keys are tickets, in any letter case; empty by default, and <see cref="TicketStyle.Key"/> needs at least one.</summary>
    /// <remarks>
    /// Without it <c>~{ticket}</c> is an error that <c>??</c> does not hide, because the branch <c>fix/utf-8</c> would have the ticket
    /// <c>utf-8</c>. The other styles and a pattern do not need it, but <see cref="TicketStyle.Scope"/> then finds only numbers.
    /// A text that is not the name of a project throws:
    /// <see href="https://dragoant.github.io/Configuration/git/#ticket"/>
    /// </remarks>
    /// <example><code>git.TicketProjects = ["ABC", "OPS"];</code></example>
    public IReadOnlyCollection<string> TicketProjects
    {
        get => _tickets.Projects;
        set => _tickets.Projects = value;
    }

    /// <summary>Your own regular expression with a group <c>ticket</c>, used in place of the styles and the projects; null by default.</summary>
    /// <remarks>
    /// A pattern without this group throws, and a match of more than 1 second is an error:
    /// <see href="https://dragoant.github.io/Configuration/git/#ticket-pattern"/>
    /// </remarks>
    /// <example><code>git.TicketPattern = "task_(?&lt;ticket&gt;[0-9]+)";</code></example>
    public string? TicketPattern
    {
        get => _tickets.Pattern;
        set => _tickets.Pattern = value;
    }

    /// <summary>Reads the subject of the last commit when the branch has no ticket; false by default.</summary>
    /// <remarks>
    /// That commit can belong to another ticket, for example after a merge. It needs the command <c>git</c>:
    /// <see href="https://dragoant.github.io/Configuration/git/#ticket-from-the-last-commit"/>
    /// </remarks>
    /// <example><code>git.TicketFromCommit = true;</code></example>
    public bool TicketFromCommit
    {
        get => _tickets.ReadsCommit;
        set => _tickets.ReadsCommit = value;
    }

    /// <inheritdoc/>
    protected override bool ShowsResults => true;

    /// <inheritdoc/>
    protected override GitContext CreateContext(ExpressionContext context) => new(context, _checkout, _tickets);

    /// <inheritdoc/>
    protected internal override void AddBuiltIns() =>
        AddFunc(Names.Branch, ctx => ctx.Branch ?? throw NoBranch())
            .AddFunc(Names.Ticket, ctx => ctx.Ticket ?? throw (ctx.Branch is null ? NoBranch() : NoTicket()))
            .AddFunc(Names.Worktree, ctx => ctx.Worktree)
            .AddFunc(Names.Port, GitPort.Find);

    private static NoValueException NoBranch() =>
        new((place, section) => Errors.NoBranch(place, section.KeyOf(PackageSection.GitBranch)));

    private static NoValueException NoTicket() =>
        new((place, section) => Errors.NoTicket(place, section.KeyOf(PackageSection.GitBranch)));

    /// <summary>The names of the functions of this extension, for a fallback or a test.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/#branch"/></remarks>
    /// <example><code>git.AddFallback(GitExtension.Names.Branch, ctx => "main");</code></example>
    public static class Names
    {
        /// <summary>Gives the current branch: <c>~{branch}</c>.</summary>
        /// <remarks>
        /// It has no value on a detached <c>HEAD</c> and without a repository. The key <c>ConfigurationExpressions:GitBranch</c> wins:
        /// <see href="https://dragoant.github.io/Configuration/git/#branch"/>,
        /// special characters: <see href="https://dragoant.github.io/Configuration/formats/#the-formats"/>
        /// </remarks>
        /// <example><code>"Main": "Server=db;Database=retail-~{branch ?? main | slug}"</code></example>
        public const string Branch = "branch";

        /// <summary>Gives the id of the task from the branch, as it is written there: <c>~{ticket}</c>.</summary>
        /// <remarks>
        /// It has no value when the branch has no ticket, and when there is no branch. Set <see cref="TicketProjects"/> first:
        /// <see href="https://dragoant.github.io/Configuration/git/#ticket"/>
        /// </remarks>
        /// <example><code>"Database": "retail-~{ticket ?? dev | lower}"</code></example>
        public const string Ticket = "ticket";

        /// <summary>Gives the name of the worktree: <c>~{worktree}</c>.</summary>
        /// <remarks>
        /// It has no value in the main checkout, in a submodule and without a repository:
        /// <see href="https://dragoant.github.io/Configuration/git/#worktree"/>
        /// </remarks>
        /// <example><code>"Queue": "orders-~{worktree ?? main}"</code></example>
        public const string Worktree = "worktree";

        /// <summary>Gives the base in the main checkout, and another port in each worktree: <c>~{port(5000)}</c>.</summary>
        /// <remarks>
        /// A worktree always gets the same port. Two worktrees can get the same one, and a port above 65535 is an error:
        /// <see href="https://dragoant.github.io/Configuration/git/#port"/>
        /// </remarks>
        /// <example><code>"Urls": "http://localhost:~{port(5000)}"</code></example>
        public const string Port = "port";
    }
}
