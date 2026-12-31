# DragoAnt.Configuration.Expressions

Write `~{...}` in a value of `appsettings.json`, `secrets.json` or `launchSettings.json`, and .NET configuration replaces it when the value is read. The value can come from the git branch, an environment variable, a file, the keyring of the system, 1Password, Vault, Docker, Kubernetes or your own function.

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
    new("Database", "retail-~{stand}"),
    new("Main", "Server=db;Password=~{password | conn}"),
]);
builder.AddConfigurationExpressions(o => o
    .AddFunc("stand", _ => "abc-50")
    .AddFunc("password", _ => "ab;cd"));

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
Console.WriteLine(builder.Configuration["Main"]);
// Server=db;Password="ab;cd"
```

In your own web application or worker, call `builder.AddConfigurationExpressions(o => o.AddExtension<GitExtension>())` after the last configuration source. `~{branch}` in a settings file is then the current git branch.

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

- **Environments.** On a host, expressions are replaced only in `Development`. Everywhere else no function runs, and an expression in a value stops the start. [Environments](https://dragoant.github.io/Configuration/environments/)
- **Errors.** The start of the host reads every value once and shows all mistakes in one error and in one entry of the log. Each one has the key, the file, a fix and a link. `ExpressionException.Code` has a stable id, such as `no-value`, for a program or an agent. [Errors](https://dragoant.github.io/Configuration/errors/)
- **Presets.** With `o.UsePresets()` one word, such as `stage`, lays a group of values over the others. [Presets](https://dragoant.github.io/Configuration/presets/)
- **Typos.** In a local environment, a variable in `ConfigurationExpressions:Vars` that no expression uses is an error that shows the nearest name. Declare a variable that your code reads with `o.AddVar(name, description, defaultValue)`, or set `o.AllowUnusedVars = true`. [Check of the names](https://dragoant.github.io/Configuration/variables/#check-of-the-names)
- **Passwords.** Use a format, such as `| conn` in a connection string, for a value with special characters. [Formats](https://dragoant.github.io/Configuration/formats/)
- **Limits.** The files have no plain secret, but a program that runs as you can still ask the stores. [Security](https://dragoant.github.io/Configuration/concepts/security/)

License: MIT.
