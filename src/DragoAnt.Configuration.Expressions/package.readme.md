# DragoAnt.Configuration.Expressions

Your .NET settings file has a password, or you edit it for every branch. Write an expression such as `~{branch}` there, and the library replaces it when the value is read. Only in development: in every other environment an expression is an error.

[Documentation](https://dragoant.github.io/Configuration/) · [Release notes](https://github.com/DragoAnt/Configuration/releases) · [Issues](https://github.com/DragoAnt/Configuration/issues)

## Use it

```sh
dotnet add package DragoAnt.Configuration.Expressions
```

This program runs as it is in a web project. It sets the environment in the code, because expressions are replaced only in `Development`:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Database", "retail-~{branch | slug}"),
    new("Main", "Server=db;Password=~{password | conn}"),
    // Only for this example: without this key the branch comes from the git repository.
    new("ConfigurationExpressions:GitBranch", "feature/abc-50"),
]);
builder.Configuration.AddExpressions(o => o
    .AddExtension<GitExtension>()
    .AddFunc("password", _ => "ab;cd")); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Database"]);
// retail-feature-abc-50
Console.WriteLine(builder.Configuration["Main"]);
// Server=db;Password="ab;cd"
```

`slug` makes a name from the branch. `conn` puts quotes around a password with a special character such as `;`, so that it does not break the connection string.

In your own application, put the values into `appsettings.Development.json` or into the user secrets. `CreateBuilder` has already added the settings files, the user secrets and the environment variables, so only the last call is left:

<!-- no-run: needs the settings file of a project and a git repository -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<GitExtension>()); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read. In a worker, write `builder.Configuration.VerifyExpressions()` after `Build()`.

In a program without a host, the expressions come last in the chain:

<!-- no-run: needs the settings files of a project and a git repository -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json", optional: true)
    .AddUserSecrets<Program>()
    .AddEnvironmentVariables()
    .AddExpressions(o => o.AddExtension<GitExtension>()) // must be last
    .Build();

configuration.VerifyExpressions();
```

It needs the packages `Microsoft.Extensions.Configuration.Json`, `.UserSecrets` and `.EnvironmentVariables`, and the variable `DOTNET_ENVIRONMENT=Development`. The [quickstart](https://dragoant.github.io/Configuration/quickstart/#a-console-program-without-a-host) has all commands from a new project to the output.

The call checks nothing at the start without `VerifyExpressions()`, and writes no log without `o.LoggerFactory`. [The configuration builder](https://dragoant.github.io/Configuration/builder/) says more.

## Functions

| Write | Value | Add |
| --- | --- | --- |
| `~{branch}`, `~{ticket}`, `~{worktree}`, `~{port(5000)}` | from git | `GitExtension` |
| `~{env(DB_PWD)}`, `~{file(keys/db.txt)}`, `~{user}`, `~{machine}` | from the system | `EnvironmentExtension` |
| `~{keyring(contoso)}`, `~{keyring-user(contoso)}` | the password and the login from Windows Credential Manager, macOS Keychain, Linux Secret Service | `KeyringExtension` |
| `~{1pass(op://dev/retail/password)}` | 1Password | `OnePasswordExtension` |
| `~{vault(app/db, password)}` | Vault or OpenBao | `VaultExtension` |
| `~{docker(contoso-db, 5432)}` | the host port of a container | `DockerExtension` |
| `~{kube(namespace)}` | the current context of kubectl | `KubernetesExtension` |
| `~{var(Domain)}` | the key `ConfigurationExpressions:Vars:Domain`, a value for many settings | nothing |
| `~{config(Section:Key)}` | another key | nothing |
| `~{preset}` | the name of the chosen preset | `o.UsePresets()` |

[Reference](https://dragoant.github.io/Configuration/reference/) has all functions, formats and options.

AWS and Azure are in their own packages: [DragoAnt.Configuration.Expressions.Aws](https://www.nuget.org/packages/DragoAnt.Configuration.Expressions.Aws) and [DragoAnt.Configuration.Expressions.Azure](https://www.nuget.org/packages/DragoAnt.Configuration.Expressions.Azure).

## Good to know

- **Environments.** Expressions are replaced only in `Development`. Everywhere else no function runs, and an expression in a value is an error. [Environments](https://dragoant.github.io/Configuration/environments/)
- **Errors.** `VerifyExpressions()` reads every value once and shows all mistakes in one error. Each one has the key, the file, a fix and a link. `ExpressionException.Code` has a stable id, such as `no-value`, for a program or an agent. [Errors](https://dragoant.github.io/Configuration/errors/)
- **Presets.** With `o.UsePresets()` one word, such as `stage`, lays a group of values over the others. [Presets](https://dragoant.github.io/Configuration/presets/)
- **Typos.** In a local environment, a variable in `ConfigurationExpressions:Vars` that no expression uses is an error that shows the nearest name. Declare a variable that your code reads with `o.AddVar(name, description, defaultValue)`, or set `o.AllowUnusedVars = true`. [Check of the names](https://dragoant.github.io/Configuration/variables/#check-of-the-names)
- **Passwords.** Use a format, such as `| conn` in a connection string, for a value with special characters. [Formats](https://dragoant.github.io/Configuration/formats/)
- **Limits.** The files have no plain secret, but a program that runs as you can still ask the stores. [Security](https://dragoant.github.io/Configuration/concepts/security/)

License: MIT.
