# Environments and modes

Expressions are replaced only in the environment `Development`. In every other environment an expression is an error, and no function runs; only code that changes `builder.Environment` itself must say it with [`o.EnvironmentName`](#say-the-environment-yourself).

This is the rule that the .NET host uses for user secrets. A developer machine has the stores and a person who can unlock them. A production server gets its secrets in another way.

## Modes

| Mode | When | An expression | Functions |
| --- | --- | --- | --- |
| Expand | the environment is local | is replaced | run |
| Reject | every other environment | is an [error](errors.md#not-local) | never run |

- **Expressions belong in a local file:** `secrets.json`, `appsettings.Development.json` or `launchSettings.json`. There an expression replaces a value where it stands. Only from `appsettings.json` does the value move, to one of the first two: every environment reads that file, so it has only plain values.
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

`AddExpressions` finds the environment by itself:

- **On a usual host** it is the environment that the host has read. The key `environment` in `appsettings.json` and a variable `ENVIRONMENT` do not change it. Usual hosts are `WebApplication.CreateBuilder`, `CreateSlimBuilder`, `Host.CreateApplicationBuilder`, `Host.CreateDefaultBuilder` and `WebApplicationFactory`, and also `new HostBuilder()`, as in Azure Functions, and `new WebHostBuilder()`.
- **Without a host** it is the key `environment` of a source in memory, of the command line, or of environment variables with a prefix, together with the variables `DOTNET_ENVIRONMENT` and `ASPNETCORE_ENVIRONMENT`. Each of them that is set must be local. A file does not count, and neither does a section of it.
- **When nothing is set** it is `Production`.

When you pass an `ExpressionMode`, no environment counts: see [Choose the mode yourself](builder.md#choose-the-mode-yourself).

### When it is not certain

Sometimes the call cannot know what the host has read:

- the sources of the host were removed, for example with `Sources.Clear()`, or a source between them names another environment,
- the code has set `builder.Configuration["Environment"]` to another name than the one of the host,
- the host has no defaults, such as `Host.CreateEmptyApplicationBuilder`, or it is the `WebHost` of ASP.NET Core 2,
- the call is in `ConfigureHostConfiguration`, where the host has not read its environment yet. Move it to `ConfigureAppConfiguration`,
- there is no host, but the builder looks like the one of a host: it has a base path from `SetBasePath`, the key `contentRoot`, or variables with the prefix `DOTNET_` or `ASPNETCORE_`.

Then every place that can name the environment counts, and nothing is guessed:

| The names that are found | Result |
| --- | --- |
| one of them is not local | an expression is an [error](errors.md#not-local) |
| none | the same, with the environment `Production` |
| all are local | the call is the error [`environment-not-certain`](errors.md#environment-not-certain) |

## Say the environment yourself

`o.EnvironmentName` wins over what the call finds. Take the name from the host:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.Sources.Clear();
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.Configuration.AddExpressions(o =>
{
    o.EnvironmentName = builder.Environment.EnvironmentName;
    o.AddFunc("stand", _ => "abc-50");
}); // must be last

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
```

- With `Host.CreateDefaultBuilder` the name is `context.HostingEnvironment.EnvironmentName` in `ConfigureAppConfiguration`.
- Without a host, write `o.EnvironmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production";`.
- Do not write `"Development"` as a fixed text: then the functions run in production too.
- In a call of [`AddConfigurationExpressions`](host.md) the environment of the host counts too, so both must be local.

**The call cannot see two changes.** Set `o.EnvironmentName` when your program does this:

- It changes `builder.Environment.EnvironmentName` after the builder was made. The configuration still has the old name.
- It makes an empty host with a content root, or in the folder `C:\Windows\System32`, and then adds the same sources as a usual host by hand. The empty host has not read their environment.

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
    // Database: ~{stand} is not allowed in the environment 'Production'. Local environments: Development. Source: MemoryConfigurationProvider. Fix: use a plain value here, or set DOTNET_ENVIRONMENT, and ASPNETCORE_ENVIRONMENT when it is set, to a local environment on a computer of a developer. When the host has another environment, add the line o.EnvironmentName = builder.Environment.EnvironmentName; to the call. Docs: https://dragoant.github.io/Configuration/errors/#not-local
}
```

## Content root

The content root is the folder of the application. [Git](git.md) looks for the repository from this folder upwards, and [`file`](environment.md#file) reads a relative path from it.

- `AddExpressions` finds it: on a host it is the content root of the host. You can set `o.ContentRoot` to another folder.
- Without a host it is the base path of the builder, which `SetBasePath` sets. Without that it is the current folder: with `dotnet run` the folder of the project. The key `contentRoot`, for example from the command line, wins over both.
- The current folder can belong to another repository, for example when a tool starts somewhere else. On Linux it can also be deleted, and then only a value that needs the folder is an [error](errors.md#content-root). Set `o.ContentRoot` in both cases.
- With an [`ExpressionMode`](builder.md#choose-the-mode-yourself) in the call it is not looked for. Without `o.ContentRoot`, Git and a relative path are then an [error](errors.md#content-root).
- A relative `o.ContentRoot` is an error for Git, for a relative path in `file` and for a [started command](functions.md#commands).
- For a content root that is a link, Git looks in the real folder first. [Git](git.md) says where this does not work.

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
