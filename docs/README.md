# DragoAnt.Configuration.Expressions

Your .NET settings file has a password, or you edit it for every branch. Write an expression such as `~{branch}` there, and the library replaces it when the value is read. Only in development: in every other environment an expression is an error.

```jsonc
{
  "Database": "retail-~{branch | slug}",
  "Password": "~{keyring(contoso)}"
}
```

On the branch `feature/abc-50` your code reads `retail-feature-abc-50` for `Database`, and for `Password` the password from the keyring of your system. `slug` makes a name from the branch: small letters, digits and `-`.

The library has two uses:

- **No plain password in a settings file.** The file holds a reference, and a store holds the password.
- **One profile instead of one for each branch.** The value follows the git branch, the worktree or your own function.

## When not to use it

- **Secrets in production.** Use your secret store, or a configuration provider for it.
- **One plain local password and nothing else.** `dotnet user-secrets` is enough.
- **Services that you start together.** .NET Aspire starts them and gives them their addresses and connection strings.

[Comparison](concepts/compare.md) has a table of these and other tools.

## Start

| You want | Read |
| --- | --- |
| to see it work in five minutes | [Quickstart](quickstart.md) |
| to keep the settings of your own machine, also for an agent | [Local settings in secrets.json](secrets-json.md) |
| to add your own function | [Functions](functions.md) |
| to share functions in a company | [Your own extension](extensions.md) |
| to use a password in a connection string or an address | [Formats](formats.md) |
| to choose one of several environments by name | [Presets](presets.md) |
| to use it in a container or in CI | [Containers and CI](containers.md) |
| to write tests | [Testing](testing.md) |
| to look up a function, a format or an option | [Reference](reference.md) |
| to understand an error | [Errors](errors.md) |
| to know what it protects from | [Security](concepts/security.md) |

## Where a value can come from

| Source | Example | Page |
| --- | --- | --- |
| environment variable, file, user, machine | `~{env(DB_PWD)}` | [Environment](environment.md) |
| git branch, ticket, worktree, port | `~{branch}` | [Git](git.md) |
| 1Password | `~{1pass(op://dev/retail/password)}` | [1Password](1password.md) |
| keyring of Windows, macOS or Linux, the password and the login | `~{keyring(contoso)}`, `~{keyring-user(contoso)}` | [Keyring](keyring.md) |
| Vault or OpenBao | `~{vault(app/db, password)}` | [Vault](vault.md) |
| port of a container | `~{docker(contoso-db, 5432)}` | [Docker](docker.md) |
| context of kubectl | `~{kube(namespace)}` | [Kubernetes](kubernetes.md) |
| AWS Secrets Manager, Parameter Store | `~{aws-secret(contoso/db)}`, `~{aws-param(/contoso/api/key)}` | [AWS](aws.md) |
| Azure Key Vault | `~{azure-secret(contoso-dev, db-password)}` | [Azure](azure.md) |
| a value that many settings use, from the section `ConfigurationExpressions:Vars` | `~{var(Domain)}` | [Variables](variables.md) |
| another key of the configuration | `~{config(Section:Key)}` | [Syntax](syntax.md#read-another-key) |
| the name of the chosen preset | `~{preset}` | [Presets](presets.md#the-name-in-a-value) |

## Packages

| Package | What is in it |
| --- | --- |
| [DragoAnt.Configuration.Expressions](https://www.nuget.org/packages/DragoAnt.Configuration.Expressions) | the engine, Environment, Git, 1Password, Keyring, Vault, Docker, Kubernetes |
| [DragoAnt.Configuration.Expressions.Aws](https://www.nuget.org/packages/DragoAnt.Configuration.Expressions.Aws) | AWS |
| [DragoAnt.Configuration.Expressions.Azure](https://www.nuget.org/packages/DragoAnt.Configuration.Expressions.Azure) | Azure |

An extension does nothing until you add it with `AddExtension`.

## For an AI agent

The [agent skill](https://github.com/DragoAnt/Configuration/tree/main/skills/dragoant-configuration-expressions) tells an agent how to use the library without reading a secret. The first package has it too, in the folder `skills`. Copy it to the place where your agent looks for skills.

## The examples

Most examples on these pages are a complete `Program.cs` of a web project, and the `// ` lines after `Console.WriteLine` are the output. A small one looks like this:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Database", "retail-~{branch | slug}"),
    new("ConfigurationExpressions:GitBranch", "feature/abc-50"),
]);
builder.Configuration.AddExpressions(o => o.AddExtension<GitExtension>()); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Database"]);
// retail-feature-abc-50
```

- `["--environment=Development"]` stands in place of `args`, so that the example runs the same everywhere. A program without an environment runs as `Production`, and there an expression is an [error](environments.md). In your application, write `args` and set the environment in the launch profile.
- `AddInMemoryCollection` stands in place of your settings files. In your application, `CreateBuilder` has already added the files, the user secrets and the environment variables. The expressions come after the last source.
- A small example reads its value from the builder and starts nothing. In your application, write `app.Configuration.VerifyExpressions();` right after `Build()`: it finds all wrong expressions at the start, not one by one when they are read.
- The key `ConfigurationExpressions:GitBranch` stands in place of your git repository. In your application, leave it out.
- In a worker or a console application, write [`Host.CreateApplicationBuilder`](builder.md#in-an-application) in place of `WebApplication.CreateBuilder`.
- `ConfigurationBuilder` is only in the examples for a program without a host, such as those on the page [The configuration builder](builder.md), and for [tests](testing.md#test-your-own-functions) that start no application.

## Supported targets

All three packages have a build for .NET Standard 2.0, .NET 10 and .NET 11. The build for .NET Standard is tested on .NET Framework 4.8 and .NET 9, and was tried by hand in a web host on .NET 8. The functions, the settings and the errors are the same everywhere, with these differences on .NET Framework:

- `file` cannot read a named pipe.
- A path such as `ab:c` is an error of `file` and not a missing file.
- A proxy variable such as `HTTPS_PROXY` that cannot be read is an error of `vault`.
- In a console with UTF-8, a command that reads its input gets a byte order mark and not an empty input.

A secure connection uses the TLS versions that your system and your application allow. The library does not change them.

The examples in these pages use new C#. A .NET Framework project has C# 7.3 by default, so set `<LangVersion>latest</LangVersion>` in the project file, and add `using System;` and `using System.IO;` where an example needs them. These examples do not compile on .NET Framework:

| Example | Why | Use |
| --- | --- | --- |
| all with `WebApplication` or `WebApplicationFactory`, so most of them | ASP.NET Core of today is only for .NET | [`Host.CreateApplicationBuilder`](builder.md#in-an-application), with the package `Microsoft.Extensions.Hosting` and the `using` lines that are shown there |
| the repository or folder in [Environment](environment.md), [Git](git.md) and [Your own extension](extensions.md#add-functions-to-an-extension) | `Directory.CreateTempSubdirectory` does not exist | a folder of your own |
| the two formats `short` in [Formats](formats.md#formats-of-an-extension) | a range such as `value[..3]` does not exist | `value.Substring(0, 3)` |
| the message in [Must be last](builder.md#must-be-last) | `Split` with a text does not exist | `IndexOf` and `Substring` |

The build for .NET 11 adds two things for the commands that the library starts, such as `op` or `kubectl`:

- On Windows, a running command ends when your application is killed.
- A running command does not hold files or pipes of your application open.
