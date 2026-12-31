# DragoAnt.Configuration.Expressions

[![ci](https://github.com/DragoAnt/Configuration/actions/workflows/ci.yml/badge.svg)](https://github.com/DragoAnt/Configuration/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/DragoAnt.Configuration.Expressions.svg)](https://www.nuget.org/packages/DragoAnt.Configuration.Expressions)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Write `~{...}` in a value of `appsettings.json`, `secrets.json` or `launchSettings.json`, and .NET configuration replaces it when the value is read. The value can come from the git branch, an environment variable, a file, the keyring of the system, 1Password, Vault, AWS, Azure or your own function. The files keep only the expression, so they need no plain password, and one profile works for every branch.

![Three parts: a settings file with expressions, the values that the code reads on the branch feature/abc-50, and the error for a mistyped variable with its fix](docs/images/overview.png)

## Give it to your AI agent

The agent skill is in [skills/dragoant-configuration-expressions](https://github.com/DragoAnt/Configuration/tree/main/skills/dragoant-configuration-expressions). The NuGet package has the same folder below `skills`. Copy the folder to the place where your agent looks for skills. Then ask, for example:

```text
Move the database password from appsettings.Development.json to 1Password.
Use DragoAnt.Configuration.Expressions.
```

The settings file holds only the reference to the password, so an agent that reads the file does not see the password. The settings of your own machine go into the user secrets file in the same way: [Local settings in secrets.json](https://dragoant.github.io/Configuration/secrets-json/) has the steps and a check that shows no value. This does not stop a program that runs as you: read [Security](https://dragoant.github.io/Configuration/concepts/security/).

## Requirements

| What | Needed |
| --- | --- |
| .NET | .NET 8 or later, or .NET Framework: the package has `netstandard2.0`, `net10.0` and `net11.0`. The tests run on .NET 9, 10 and 11 and on .NET Framework 4.8 |
| Other packages | `Microsoft.Extensions.Configuration` 10.0.0 or later, on .NET 11 version 11.0.0 or later; NuGet brings it |
| `keyring` on Windows and macOS | nothing |
| `keyring` on Linux | the command `secret-tool` and a running keyring, such as GNOME Keyring |
| `1pass`, `docker`, `kube` | their command: `op`, `docker`, `kubectl` |

## Use it

```sh
dotnet add package DragoAnt.Configuration.Expressions
```

`appsettings.Development.json`:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=localhost;Database=~{branch | conn};Password=~{1pass(op://dev/retail/password) | conn}"
  }
}
```

`Program.cs`:

<!-- no-run: needs a web host and a 1Password account -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.AddConfigurationExpressions(o => o
    .AddExtension<GitExtension>()
    .AddExtension<OnePasswordExtension>());

var app = builder.Build();
app.MapGet("/", () => "ok");
app.Run();
```

On the branch `feature/abc-50` the database is `feature/abc-50`. Your code reads `ConnectionStrings:Main` as before.

This program needs no account and runs as it is in a web project. It sets the environment in the code, because expressions are replaced only in `Development`:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.AddConfigurationExpressions(o => o.AddFunc("stand", _ => "abc-50"));

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
```

For a program without a host, read [Without a host](https://dragoant.github.io/Configuration/builder/).

## Which function

| You want | Write | Add |
| --- | --- | --- |
| the git branch | `~{branch}` | `GitExtension` |
| the id of the task in the branch | `~{ticket}` | `GitExtension` with `TicketProjects` |
| the name of the worktree | `~{worktree}` | `GitExtension` |
| another port in each worktree | `~{port(5000)}` | `GitExtension` |
| an environment variable | `~{env(DB_PWD)}` | `EnvironmentExtension` |
| a file, such as a container secret | `~{file(/run/secrets/db)}` | `EnvironmentExtension` |
| the user or the machine | `~{user}`, `~{machine}` | `EnvironmentExtension` |
| a password from the keyring of the system | `~{keyring(contoso)}` | `KeyringExtension` |
| the login of the same entry | `~{keyring-user(contoso)}` | `KeyringExtension` |
| a password from 1Password | `~{1pass(op://dev/retail/password)}` | `OnePasswordExtension` |
| a secret from Vault or OpenBao | `~{vault(app/db, password)}` | `VaultExtension` |
| the host port of a container | `~{docker(contoso-db, 5432)}` | `DockerExtension` |
| the current Kubernetes namespace | `~{kube(namespace)}` | `KubernetesExtension` |
| a secret or a parameter from AWS | `~{aws-secret(contoso/db)}`, `~{aws-param(/contoso/api/key)}` | `AwsExtension`, package `DragoAnt.Configuration.Expressions.Aws` |
| a secret from Azure Key Vault | `~{azure-secret(contoso-dev, db-password)}` | `AzureExtension`, package `DragoAnt.Configuration.Expressions.Azure` |
| a value that many settings use, from the section `ConfigurationExpressions:Vars` | `~{var(Domain)}` | nothing, it is built in |
| another key of the configuration | `~{config(Section:Key)}` | nothing, it is built in |
| the name of the chosen [preset](https://dragoant.github.io/Configuration/presets/) | `~{preset}` | `o.UsePresets()` |
| your own value | `~{stand}` | `o.AddFunc("stand", ctx => ...)` |

[Reference](https://dragoant.github.io/Configuration/reference/) has all functions, formats and options.

## Key features

- **Read time, not load time.** A value is replaced when it is read. An override and a reloaded file work as before. [How it works](https://dragoant.github.io/Configuration/concepts/how-it-works/)
- **Only in development.** In every other environment no function runs, and an expression in a value stops the start. [Environments](https://dragoant.github.io/Configuration/environments/)
- **All mistakes at the start.** One error lists every wrong key, with the fix and a link. [Errors](https://dragoant.github.io/Configuration/errors/)
- **Special characters.** A format makes a password safe for a connection string, JSON or an address. [Formats](https://dragoant.github.io/Configuration/formats/)
- **One package for a company.** Put your functions in one method, `AddContoso()`, and use it in every project. [Extensions](https://dragoant.github.io/Configuration/extensions/)

## Documentation

Everything is on [dragoant.github.io/Configuration](https://dragoant.github.io/Configuration/).

| Page | What is in it |
| --- | --- |
| [Quickstart](https://dragoant.github.io/Configuration/quickstart/) | from an empty web application to a value that follows the branch |
| [Samples](https://dragoant.github.io/Configuration/samples/) | a web application, a console application, tests and a container |
| [Local settings in secrets.json](https://dragoant.github.io/Configuration/secrets-json/) | the settings of one machine, also for an agent |
| [Functions](https://dragoant.github.io/Configuration/functions/) | names, schemas, fallbacks, timeouts, commands |
| [Syntax](https://dragoant.github.io/Configuration/syntax/) | the grammar, escapes, quotes in shells |
| [Reference](https://dragoant.github.io/Configuration/reference/) | tables of all functions, formats, options and limits |
| [Containers and CI](https://dragoant.github.io/Configuration/containers/) | `docker run`, secrets as files |
| [Testing](https://dragoant.github.io/Configuration/testing/) | overrides in `WebApplicationFactory` |
| [Security](https://dragoant.github.io/Configuration/concepts/security/) | what it protects from, and what not |
| [Comparison](https://dragoant.github.io/Configuration/concepts/compare/) | other packages for the same job |

## Questions, ideas and honest criticism

All three are welcome in the [issues](https://github.com/DragoAnt/Configuration/issues). A small example is worth more than a long text. To change the code, read [CONTRIBUTING](CONTRIBUTING.md).

## License

[MIT](LICENSE). The lookup of a git repository is adapted from dotnet/sourcelink, see [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md).
