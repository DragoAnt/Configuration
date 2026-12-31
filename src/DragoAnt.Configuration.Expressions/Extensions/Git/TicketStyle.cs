namespace DragoAnt.Configuration.Expressions;

/// <summary>How a team writes the id of a task; with several styles the first one in this order wins.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/git/#ticket"/></remarks>
/// <example><code>git.TicketStyles = TicketStyle.Key | TicketStyle.Scope;</code></example>
[Flags]
public enum TicketStyle
{
    /// <summary>Letters and a number, as in Jira, YouTrack and Linear: <c>feature/ABC-50-login</c> gives <c>ABC-50</c>.</summary>
    /// <remarks>
    /// The default. It needs <see cref="GitExtension.TicketProjects"/>. The id is at the start of the name or after a <c>/</c>:
    /// <see href="https://dragoant.github.io/Configuration/git/#ticket"/>
    /// </remarks>
    /// <example><code>git.TicketStyles = TicketStyle.Key;</code></example>
    Key = 1,

    /// <summary>A number, as in GitHub and GitLab: <c>123-login</c>, <c>#123</c> and <c>gh-123</c> give <c>123</c>.</summary>
    /// <remarks>
    /// A number alone, as in <c>feature/123</c>, is not a ticket:
    /// <see href="https://dragoant.github.io/Configuration/git/#ticket"/>
    /// </remarks>
    /// <example><code>git.TicketStyles = TicketStyle.Number;</code></example>
    Number = 2,

    /// <summary>The number or key in the brackets of Conventional Commits: <c>fix(#123): text</c> gives <c>123</c>.</summary>
    /// <remarks>
    /// A key, as in <c>feat(ABC-50)</c>, counts only when its project is in <see cref="GitExtension.TicketProjects"/>.
    /// Brackets with another text, as in <c>feat(login)</c>, give no ticket:
    /// <see href="https://dragoant.github.io/Configuration/git/#ticket"/>
    /// </remarks>
    /// <example><code>git.TicketStyles = TicketStyle.Scope;</code></example>
    Scope = 4,
}
