# Environments and modes

Expressions are replaced only in the environment `Development`. In every other environment an expression is an error, and no function runs.

This is the rule that the .NET host uses for user secrets. A developer machine has the stores and a person who can unlock them. A production server gets its secrets in another way.

## Modes

| Mode | When | An expression | Functions |
| --- | --- | --- | --- |
| Expand | the environment is local | is replaced | run |
| Reject | every other environment | is an [error](errors.md#not-local) | never run |

- **Expressions belong in `secrets.json` or `appsettings.Development.json`.** Every environment reads `appsettings.json`, so it has only plain values.
- **Only the value that counts is checked.** When a later source has a plain value for the same key, the expression below it is ignored.
- `~{{` and the prefix directive work in both modes. A value without an expression is the same everywhere.
- One mode counts for all values, also after a [second call](builder.md#call-it-once-and-last).

Will my application start? With [`VerifyExpressions()`](builder.md#verify) after `Build()`, for a value with an expression:

```mermaid
flowchart TD
    value["A setting has an expression"] --> later{"Does a later source have<br/>a plain value for the key?"}
    later -- yes --> plain["It starts with the plain value"]
    later -- no --> local{"Is the environment local?"}
    local -- no --> error["The start stops with an error"]
    local -- yes --> replaced{"Can the expression<br/>be replaced?"}
    replaced -- yes --> works["It starts with the real value"]
    replaced -- no --> error
```

An expression cannot be replaced when, for example, its function is not added or the store is locked. Without `VerifyExpressions()` the application starts, and the error comes when the key is read. The check also looks at the [names in the section of the package](variables.md#check-of-the-names). An [environment variable that is not yours](containers.md#environment-variables-that-are-not-yours) stays plain text and stops nothing.

## Which environment counts

`AddExpressions` finds the environment by itself. It takes the first of these:

1. On a host, the environment that the host has read. The key `environment` in `appsettings.json` and a variable `ENVIRONMENT` do not change it.
2. Without a host, the key `environment` of a source in memory, of the command line, or of environment variables with a prefix.
3. Without a host, the variables `DOTNET_ENVIRONMENT` and `ASPNETCORE_ENVIRONMENT`. When both are set, both must be local.
4. `Production`.

When you pass an `ExpressionMode`, no environment counts: see [Choose the mode yourself](builder.md#choose-the-mode-yourself).

## Add a local environment

The program sets its environment in the code, so that you see the result:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Local"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.Configuration.AddExpressions(o =>
{
    o.LocalEnvironments.Add("Local");
    o.AddFunc("stand", _ => "abc-50");
}); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
```

Upper and lower case do not matter here. To replace expressions in every environment, call `o.ExpandEverywhere()`. Use it for a container that runs on your own machine, see [Containers and CI](containers.md). A later call cannot undo it.

Neither counts when [you pass the mode yourself](builder.md#choose-the-mode-yourself).

**Warning:** in Expand mode, everybody who can write a configuration source can run your functions. Read [Security](concepts/security.md#a-shared-remote-store) before you use a shared store as a source.

## A console application

A console application without `DOTNET_ENVIRONMENT` runs as `Production`, so an expression is an error. Set the variable, in the shell or in the launch profile:

```sh
DOTNET_ENVIRONMENT=Development dotnet run
```

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
dotnet run
```

This is so with a host and with a `ConfigurationBuilder`. The next program has no host, and nobody has set the variable:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Database", "retail-~{stand}")])
    .AddExpressions(o => o.AddFunc("stand", _ => "abc-50")) // must be last
    .Build();

try
{
    _ = configuration["Database"];
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Message);
    // Database: ~{stand} is not allowed in the environment 'Production'. Local environments: Development. Source: MemoryConfigurationProvider. Fix: use a plain value here, or set DOTNET_ENVIRONMENT to a local environment on a computer of a developer. Docs: https://dragoant.github.io/Configuration/errors/#not-local
}
```

## Content root

The content root is the folder of the application. [Git](git.md) looks for the repository from this folder upwards, and [`file`](environment.md#file) reads a relative path from it.

- `AddExpressions` finds it: on a host it is the content root of the host. You can set `o.ContentRoot` to another folder.
- Without a host it is the base path of the builder, which `SetBasePath` sets. Without that it is the current folder: with `dotnet run` the folder of the project. The key `contentRoot`, for example from the command line, wins over both.
- The current folder can belong to another repository, for example when a tool starts somewhere else. Set `o.ContentRoot` then.
- With an [`ExpressionMode`](builder.md#choose-the-mode-yourself) in the call it is not looked for. Without `o.ContentRoot`, Git and a relative path are then an [error](errors.md#content-root).
- A relative `o.ContentRoot` is an error for Git, for a relative path in `file` and for a [started command](functions.md#commands).
- A content root that is a link is followed as text: the library goes up through the path as it is written, not through the target of the link.

## launchSettings.json

The variables of a launch profile are a configuration source, so an expression works there. `__` in a name is the `:` of a key:

```jsonc
{
  "profiles": {
    "Contoso.Orders": {
      "commandName": "Project",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development",
        "ConnectionStrings__Main": "Server=localhost;Database=retail-~{branch | slug}"
      }
    }
  }
}
```

One profile like this can replace one profile for each branch.

## What does not pass through configuration

An expression is replaced only when somebody reads the value from `IConfiguration`. It stays raw text in these places:

| Place | Why | What to do |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT` | the host needs the environment before the expressions are added | write a plain value |
| `applicationUrl` in `launchSettings.json` | the tool that starts the application reads it | remove it and set `Urls`, see [port](git.md#port) |
| code with `Environment.GetEnvironmentVariable` | it does not ask the configuration | read the key from `IConfiguration` |
| code in `Program.cs` that reads a value before `AddExpressions` | the expressions are not there yet | read it after the call |
| a file that another program reads | only .NET configuration knows the expressions | give that program its own value |
