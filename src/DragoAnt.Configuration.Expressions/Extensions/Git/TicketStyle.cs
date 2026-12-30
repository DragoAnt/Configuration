namespace DragoAnt.Configuration.Expressions;

/// <summary>How a team writes the id of a task; with several styles the first one in this order wins.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/git/#ticket"/></remarks>
/// <example><code>git.TicketStyle = TicketStyle.Key | TicketStyle.Scope;</code></example>
[Flags]
public enum TicketStyle
{
    /// <summary>Letters and a number, as in Jira, YouTrack and Linear: <c>feature/ABC-50-login</c> gives <c>ABC-50</c>.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/#ticket"/></remarks>
    /// <example><code>git.TicketStyle = TicketStyle.Key;</code></example>
    Key = 1,

    /// <summary>A number, as in GitHub and GitLab: <c>123-login</c>, <c>#123</c> and <c>gh-123</c> give <c>123</c>.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/#ticket"/></remarks>
    /// <example><code>git.TicketStyle = TicketStyle.Number;</code></example>
    Number = 2,

    /// <summary>The id in the brackets of Conventional Commits: <c>feat(ABC-50): text</c> gives <c>ABC-50</c>.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/git/#ticket"/></remarks>
    /// <example><code>git.TicketStyle = TicketStyle.Scope;</code></example>
    Scope = 4,
}
