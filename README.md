# DragoAnt.Configuration.Expressions

[![ci](https://github.com/DragoAnt/Configuration/actions/workflows/ci.yml/badge.svg)](https://github.com/DragoAnt/Configuration/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/DragoAnt.Configuration.Expressions.svg)](https://www.nuget.org/packages/DragoAnt.Configuration.Expressions)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Your .NET settings file has a password, or you edit it for every branch. Write an expression such as `~{branch}` there, and the library replaces it when the value is read. Only in development: in every other environment an expression is an error.

![On the left a settings file: the name of the database has an expression for the git branch, and the password is a reference to the keyring. In the middle the library asks git and the keyring. On the right your code reads the database retail-feature-abc-50 and the real password.](docs/images/idea.svg)

## Give it to your AI agent

The agent skill is in [skills/dragoant-configuration-expressions](https://github.com/DragoAnt/Configuration/tree/main/skills/dragoant-configuration-expressions). The NuGet package has the same folder below `skills`. Add the package to your project, then install the skill from it.

For Claude Code:

```sh
dotnet new tool-manifest
dotnet tool install dotnet-package-skills --prerelease
dotnet tool run dotnet-package-skills install --destination .claude/skills
```

For Codex, Copilot and Visual Studio, leave `--destination` out. The skill then goes to `.agents/skills`:

```sh
dotnet tool run dotnet-package-skills install
```

The tool takes the packages that a project references directly. You can also copy the folder by hand. Then ask, for example:

```text
Move the database password from appsettings.Development.json to 1Password.
Use DragoAnt.Configuration.Expressions.
```

The settings file holds only the reference to the password, so an agent that reads the file does not see the password. The settings of your own machine go into the user secrets file in the same way: [Local settings in secrets.json](https://dragoant.github.io/Configuration/secrets-json/) has the steps and a check that shows no value. This does not stop a program that runs as you: read [Security](https://dragoant.github.io/Configuration/concepts/security/).

## Requirements

**Status:** not stable yet. Before 1.0.0 a minor version can change the API, and the [changelog](CHANGELOG.md) says how to adapt. The library is not yet tested with a real account of 1Password, AWS and Azure, only with stand-ins and containers.

| What | Needed |
| --- | --- |
| .NET | .NET 8 or later, or .NET Framework: the package has `netstandard2.0`, `net10.0` and `net11.0`. The tests run on .NET 9, 10 and 11 and on .NET Framework 4.8. Trimming, a single file and native AOT are not tested, and the settings of an extension use reflection |
| Other packages | `Microsoft.Extensions.Configuration` 10.0.0 or later, on .NET 11 version 11.0.0 or later. Before .NET 11 also `Microsoft.Extensions.Hosting.Abstractions` 10.0.0 or later. On .NET 8, .NET 9 and .NET Framework also `Microsoft.Bcl.TimeProvider` 10.0.0 or later and `System.Text.Json` 10.0.16 or later. NuGet brings them |
| `keyring` on Windows and macOS | nothing |
| `keyring` on Linux | the command `secret-tool` and a running keyring, such as GNOME Keyring |
| `1pass`, `docker`, `kube` | their command: `op`, `docker`, `kubectl` |

**What it starts and reads on your machine:** the files of `.git`, and sometimes the command `git`, with `GitExtension`. The commands `op`, `docker`, `kubectl`, `security` (macOS) or `secret-tool` (Linux) start only when you use their function. [Security](https://dragoant.github.io/Configuration/concepts/security/#the-commands-it-starts) has the details. Found a security problem? [Report it in private](https://github.com/DragoAnt/Configuration/security/policy).

## Use it

```sh
dotnet add package DragoAnt.Configuration.Expressions
```

Write an expression into your local settings, here into the user secrets of the project:

```sh
dotnet user-secrets init
dotnet user-secrets set Database 'retail-~{branch | slug}'
```

An expression replaces a value where it stands, when the file is local: `secrets.json`, `appsettings.Development.json` or `launchSettings.json`. Only from `appsettings.json` does the value move, to one of the first two, because every environment reads that file.

### In a web application or a worker

Add the expressions as the last call. `CreateBuilder` has already added the settings files, the user secrets and the environment variables:

<!-- no-run: needs the user secrets of a project and a git repository -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<GitExtension>()); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", (IConfiguration configuration) => configuration["Database"]);
app.Run();
```

Start it with `dotnet run`: its launch profile sets the environment `Development`. On the branch `feature/abc-50` the page shows `retail-feature-abc-50`.

### With a ConfigurationBuilder

Here you add the sources yourself. In a new project from `dotnet new console`, run the three commands above, and add the packages of the sources. The branch comes from a git repository, so make one when there is none:

```sh
dotnet add package Microsoft.Extensions.Configuration.Json
dotnet add package Microsoft.Extensions.Configuration.UserSecrets
dotnet add package Microsoft.Extensions.Configuration.EnvironmentVariables
git init -b feature/abc-50
```

The expressions come last in the chain:

<!-- no-run: needs the user secrets of a project and a git repository -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json", optional: true)
    .AddUserSecrets<Program>()
    .AddEnvironmentVariables()
    .AddExpressions(o => o.AddExtension<GitExtension>()) // must be last: values added below are not replaced
    .Build();

configuration.VerifyExpressions();

Console.WriteLine(configuration["Database"]);
// retail-feature-abc-50
```

Run it in `Development`: a console program without this variable runs as `Production`. In sh:

```sh
DOTNET_ENVIRONMENT=Development dotnet run
```

In PowerShell:

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
dotnet run
```

A new console project has no `appsettings.json`, so the file is optional here. When you add one, set `CopyToOutputDirectory` for it: it is read from the folder of the built program.

### What the calls do

`slug` makes a name from the branch: small letters, digits and `-`. Both examples need no account.

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read. The host of a worker has no `Configuration`, so write `builder.Configuration.VerifyExpressions()` there, also after `Build()`.

With `CreateBuilder`, do not call `AddUserSecrets` again: a second one would win over the environment variables and the command line.

**What `AddExpressions` does not do:** it checks nothing at the start without `VerifyExpressions()`, and it writes no log without `o.LoggerFactory`. The second way, [`AddConfigurationExpressions` on the host builder](https://dragoant.github.io/Configuration/host/), does the same and adds the check and the log of the host.

### A password from a store

This connection string in `appsettings.Development.json` needs 1Password and its command `op`:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=localhost;Database=retail-~{branch | slug};User ID=app;Password=~{1pass(op://dev/retail/password) | conn}"
  }
}
```

<!-- no-run: needs a web host and a 1Password account -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<GitExtension>()
    .AddExtension<OnePasswordExtension>()); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", () => "ok");
app.Run();
```

`| conn` puts quotes around a password with a special character such as `;`, so that it does not break the connection string. You have one connection string per branch and no secrets in `appsettings`, and your code reads `ConnectionStrings:Main` as before.

The picture shows a settings file, the values that the code reads, and the error for a typo:

![Three parts: a settings file with expressions, the values that the code reads on the branch feature/abc-50, and the error for a mistyped variable with its fix](docs/images/overview.webp)

[The configuration builder](https://dragoant.github.io/Configuration/builder/) has everything about the call.

## When not to use it

- **Secrets in production.** Use your secret store, or a configuration provider for it.
- **One plain local password and nothing else.** `dotnet user-secrets` is enough.
- **Services that you start together.** .NET Aspire starts them and gives them their addresses and connection strings.

[Comparison](https://dragoant.github.io/Configuration/concepts/compare/) has a table of these and other tools.

## Which function

An expression is a placeholder that calls a function. Other names for this are substitution and interpolation.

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
| your own value | `~{developer}` | `o.AddFunc("developer", ctx => ...)` |

[Reference](https://dragoant.github.io/Configuration/reference/) has all functions, formats and options.

## Key features

- **Read time, not load time.** A value is replaced when it is read. An override and a reloaded file work as before. [How it works](https://dragoant.github.io/Configuration/concepts/how-it-works/)
- **Only in development.** In every other environment no function runs, and an expression in a value is an error; only code that changes `builder.Environment` itself must say it with `o.EnvironmentName`. [Environments](https://dragoant.github.io/Configuration/environments/)
- **All mistakes at the start.** With `VerifyExpressions()`, one error lists every wrong key, with the fix and a link. [Errors](https://dragoant.github.io/Configuration/errors/)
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
| [Comparison](https://dragoant.github.io/Configuration/concepts/compare/) | the tools that people use today, and other packages for the same job |

## Questions, ideas and honest criticism

All three are welcome in the [issues](https://github.com/DragoAnt/Configuration/issues). A small example is worth more than a long text. To change the code, read [CONTRIBUTING](CONTRIBUTING.md).

## Other tools by the same author

Each one works alone:

- [MonoRepo](https://github.com/DragoAnt/MonoRepo): build against the local source of a package.
- [Build.Sdk](https://github.com/DragoAnt/Build.Sdk): the same packaging and versions for every repository.
- [Roslyn](https://github.com/DragoAnt/Roslyn): rules and helpers for analyzers.

Made by [Vasiliy Fofanov](https://github.com/vfofanov).

## License

[MIT](LICENSE). The lookup of a git repository is adapted from dotnet/sourcelink, see [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md).
