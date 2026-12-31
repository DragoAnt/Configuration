namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads environment variables, files and the names of the user and the machine; it needs nothing to install.</summary>
/// <remarks>
/// The log does not show its results: <see href="https://dragoant.github.io/Configuration/environment/#env"/>
/// </remarks>
/// <example><code>o.AddExtension&lt;EnvironmentExtension&gt;();</code></example>
public sealed class EnvironmentExtension : ExpressionExtension<ExpressionContext>
{
    internal Func<string> ReadUser { get; set; } = () => Environment.UserName;

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected internal override void AddBuiltIns() =>
        AddFunc(Names.Env, (_, name) => Environment.GetEnvironmentVariable(name))
            .AddFunc(Names.File, LocalFile.Read)
            // Empty for a user id without a name, as in a container with any id: "retail-~{user}" would be the same for everybody.
            .AddFunc(Names.User, _ => ReadUser() is { Length: > 0 } user ? user : null)
            .AddFunc(Names.Machine, _ => Environment.MachineName.ToLowerInvariant());

    /// <summary>The names of the functions of this extension, for a fallback or a test.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/environment/#env"/></remarks>
    /// <example><code>env.AddFallback(EnvironmentExtension.Names.Env, (ctx, name) => "abc-50");</code></example>
    public static class Names
    {
        /// <summary>Reads an environment variable of the process: <c>~{env(DB_PWD)}</c>.</summary>
        /// <remarks>
        /// A variable that is not set has no value; an empty one gives an empty text:
        /// <see href="https://dragoant.github.io/Configuration/environment/#env"/>,
        /// special characters: <see href="https://dragoant.github.io/Configuration/formats/#the-formats"/>
        /// </remarks>
        /// <example><code>"Main": "Server=db;Password=~{env(DB_PWD) | conn}"</code></example>
        public const string Env = "env";

        /// <summary>Reads a text file of at most 1 MB without its last line break: <c>~{file(keys/db.txt)}</c>.</summary>
        /// <remarks>
        /// A relative path starts at the content root. A file that does not exist has no value; one that cannot be read is an error:
        /// <see href="https://dragoant.github.io/Configuration/environment/#file"/>,
        /// special characters: <see href="https://dragoant.github.io/Configuration/formats/#the-formats"/>
        /// </remarks>
        /// <example><code>"Main": "Server=db;Password=~{file(keys/db.txt) | conn}"</code></example>
        public const string File = "file";

        /// <summary>Gives the name of the user that runs the application: <c>~{user}</c>.</summary>
        /// <remarks>
        /// The name can have a space. A user id without a name, as in some containers, has no value: <see href="https://dragoant.github.io/Configuration/environment/#user"/>,
        /// special characters: <see href="https://dragoant.github.io/Configuration/formats/#the-formats"/>
        /// </remarks>
        /// <example><code>"Main": "Server=db;User ID=~{user | conn}"</code></example>
        public const string User = "user";

        /// <summary>Gives the name of the machine in lower case: <c>~{machine}</c>.</summary>
        /// <remarks><see href="https://dragoant.github.io/Configuration/environment/#machine"/></remarks>
        /// <example><code>"Queue": "orders-~{machine}"</code></example>
        public const string Machine = "machine";
    }
}
