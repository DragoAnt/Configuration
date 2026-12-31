# Environments and modes

On a host, expressions are replaced only in the environment `Development`. In every other environment an expression is an error, and no function runs.

This is the rule that the .NET host uses for user secrets. A developer machine has the stores and a person who can unlock them. A production server gets its secrets in another way.

## Modes

| Mode | When | An expression | Functions |
| --- | --- | --- | --- |
| Expand | the environment is local | is replaced | run |
| Reject | every other environment | is an [error](errors.md#not-local) | never run |

- **Only the value that counts is checked.** When a later source has a plain value for the same key, the expression below it is ignored. So `appsettings.json` can have an expression, and production sets the key with an environment variable.
- `~{{` and the prefix directive work in both modes. A value without an expression is the same everywhere.
- Each call of `AddConfigurationExpressions` chooses the mode again. The last call counts, for all values.

Will my application start? For a value with an expression:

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

An expression cannot be replaced when, for example, its function is not added or the store is locked. The start also checks the [names in the section of the package](variables.md#check-of-the-names). An [environment variable that is not yours](containers.md#environment-variables-that-are-not-yours) stays plain text and stops nothing.

## Add a local environment

The program sets its environment in the code, so that you see the result:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Local"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.AddConfigurationExpressions(o =>
{
    o.LocalEnvironments.Add("Local");
    o.AddFunc("stand", _ => "abc-50");
});

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
```

Upper and lower case do not matter here. To replace expressions in every environment, call `o.ExpandEverywhere()`. Use it for a container that runs on your own machine, see [Containers and CI](containers.md). A later call cannot undo it.

Both count only with a host. Without one [you give the mode yourself](#a-console-application).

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

A program [without a host](builder.md) has no environment. It uses a `ConfigurationBuilder`, and you give the mode yourself:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Database", "retail-~{stand}")])
    .AddExpressions(ExpressionMode.Reject, o => o.AddFunc("stand", _ => "abc-50"))
    .Build();

try
{
    _ = configuration["Database"];
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Message);
    // Database: ~{stand} is not allowed: the mode is Reject, which replaces nothing. Source: MemoryConfigurationProvider. Fix: use a plain value here, or pass ExpressionMode.Expand. Docs: https://dragoant.github.io/Configuration/errors/#not-local
}
```

## Content root

The content root is the folder of the application. [Git](git.md) looks for the repository from this folder upwards, and [`file`](environment.md#file) reads a relative path from it.

- A host sets it. You can set `o.ContentRoot` to another folder.
- Without a host, set `o.ContentRoot` to an absolute path. Without it, Git and a relative path are an [error](errors.md#content-root).
- A relative `o.ContentRoot` is an error for Git, for a relative path in `file` and for a [started command](functions.md#commands).
- The current folder is never used, because it can belong to another repository.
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
| code in `Program.cs` that reads a value before `AddConfigurationExpressions` | the expressions are not there yet | read it after the call |
| a file that another program reads | only .NET configuration knows the expressions | give that program its own value |
