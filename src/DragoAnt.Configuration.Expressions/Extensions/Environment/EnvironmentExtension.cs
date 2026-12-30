namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads environment variables, files and the names of the user and the machine.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/environment/"/></remarks>
/// <example><code>o.AddExtension&lt;EnvironmentExtension&gt;();</code></example>
public sealed class EnvironmentExtension : ExpressionExtension<ExpressionContext>
{
    private const string User = "user";
    private const string Machine = "machine";

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected internal override void AddBuiltInFunctions() =>
        AddFunc(Names.Env, (_, name) => Environment.GetEnvironmentVariable(name))
            .AddFunc(Names.File, LocalFile.Read)
            .AddFunc(User, _ => Environment.UserName)
            .AddFunc(Machine, _ => Environment.MachineName.ToLowerInvariant());

    /// <summary>The names of the functions as they are written in a value.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/environment/"/></remarks>
    /// <example><code>env.AddFallback(EnvironmentExtension.Names.Env, (ctx, name) => "abc-50");</code></example>
    public static class Names
    {
        /// <summary>Reads an environment variable: <c>~{env(DB_PWD)}</c>.</summary>
        /// <remarks>
        /// <see href="https://dragoant.github.io/Configuration/environment/#env"/>,
        /// special characters: <see href="https://dragoant.github.io/Configuration/formats/"/>
        /// </remarks>
        /// <example><code>"Main": "Server=db;Password=~{env(DB_PWD) | conn}"</code></example>
        public const string Env = "env";

        /// <summary>Reads a text file of at most 1 MB without its last line break: <c>~{file(keys/db.txt)}</c>.</summary>
        /// <remarks>
        /// <see href="https://dragoant.github.io/Configuration/environment/#file"/>,
        /// special characters: <see href="https://dragoant.github.io/Configuration/formats/"/>
        /// </remarks>
        /// <example><code>"Main": "Server=db;Password=~{file(keys/db.txt) | conn}"</code></example>
        public const string File = "file";
    }
}
