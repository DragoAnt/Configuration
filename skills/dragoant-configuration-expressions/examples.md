# Examples

Every program here is a complete `Program.cs` of a web project. The lines after a `Console.WriteLine` that start with `//` are its output. The examples keep the values and the environment in the code, so that you can run them. In an application the values are in `secrets.json` or `appsettings.Development.json`, never in `appsettings.json`, and `args` stands in place of `["--environment=Development"]`: do not copy that list into an application. There, write `app.Configuration.VerifyExpressions();` right after `Build()` too. Most examples here only read a value, so they have no `Build()`.

## The smallest one

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("stand", ctx => "abc-50")); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
```

`AddExpressions` finds the environment by itself. In `Development` it replaces expressions. Everywhere else it runs nothing, and an expression is an error.

A program without a host takes the environment from `DOTNET_ENVIRONMENT` and `ASPNETCORE_ENVIRONMENT`, and from a key `environment` in memory, on the command line or in variables with a prefix. Each that is set must be local, and without any of them it is `Production`. A test gives the mode itself, `ExpressionMode.Expand` or `ExpressionMode.Reject`: see `testing.md`.

## A database for each branch

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Main", "Server=db;Database=retail-~{stand}"),
    // Only for this example: without this key the branch comes from the git repository.
    new("ConfigurationExpressions:GitBranch", "feature/abc-50"),
]);
builder.Configuration.AddExpressions(o => o
    .AddExtension<GitExtension>(git => git
        .AddFunc("stand", ctx => ctx.Branch?.Split('/')[^1]))); // must be last

Console.WriteLine(builder.Configuration["Main"]);
// Server=db;Database=retail-abc-50
```

- `ctx.Branch` is `null` when there is no branch, for example on a detached `HEAD`. The function here then returns `null`, which is no value, so `??` counts: `~{stand ?? dev}`.
- The repository is found from the content root. On a host it is the one of the host. Without a host it is the folder of `SetBasePath`, or the current folder. Only with an `ExpressionMode` you set `o.ContentRoot` yourself.

In `launchSettings.json` one profile is enough for all branches. The variables of a profile are a configuration source:

```jsonc
{
  "profiles": {
    "Retail": {
      "commandName": "Project",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development", // read before configuration: no expression here
        "ConnectionStrings__Main": "Server=db;Database=retail-~{stand};Password=~{env(DB_PWD) | conn}"
      }
    }
  }
}
```

## Special characters

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Db", "Server=db;Password=~{password | conn};Database=retail"),
    new("Queue", "amqp://app:~{password | url}@mq"),
    new("Json", """{"pwd":"~{password | json}"}"""),
]);
builder.Configuration.AddExpressions(o => o.AddFunc("password", ctx => "a;b@c\"d")); // must be last

Console.WriteLine(builder.Configuration["Db"]);
// Server=db;Password='a;b@c"d';Database=retail
Console.WriteLine(builder.Configuration["Queue"]);
// amqp://app:a%3Bb%40c%22d@mq
Console.WriteLine(builder.Configuration["Json"]);
// {"pwd":"a;b@c\"d"}
```

Your own format: `o.AddFormat("xml", value => SecurityElement.Escape(value)!)`, then `~{password | trim | xml}`. Formats run from left to right, also on the fallback. In an extension, call `AddFormat` next to `AddFunc`: the format then works for all values.

A standard name such as `trim` can be used again only when its group is off: `o.UseTextFormats = false` removes `lower`, `upper`, `slug`, `trim`, `base64` and `unbase64`, and `o.UseEscapeFormats = false` removes `conn`, `json` and `url`. Without the second group nothing protects the text around a password.

## Environment variables and files

```csharp
using DragoAnt.Configuration.Expressions;

Environment.SetEnvironmentVariable("CONTOSO_STAND", "abc-50");
File.WriteAllText("db.txt", "hunter2\n");

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Stand", "~{env(CONTOSO_STAND)}"),
    new("Region", "~{env(CONTOSO_REGION) ?? west}"),
    new("Password", "~{file(db.txt)}"),
]);
builder.Configuration.AddExpressions(o => o.AddExtension<EnvironmentExtension>()); // must be last

Console.WriteLine(builder.Configuration["Stand"]);
// abc-50
Console.WriteLine(builder.Configuration["Region"]);
// west
Console.WriteLine(!string.IsNullOrEmpty(builder.Configuration["Password"]));
// True
```

- An empty variable is a value. A missing one is no value.
- A relative path starts at the content root. The last line break of the file is removed. The limit is 1 MB.

## One value from another key

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("ConfigurationExpressions:Vars:Domain", "~{stand}.contoso.com"),
    new("Api", "https://api.~{var(Domain)}"), // the short form of the next line
    new("Shop", "https://shop.~{config(ConfigurationExpressions:Vars:Domain)}"),
]);
builder.Configuration.AddExpressions(o => o.AddFunc("stand", ctx => "abc-50")); // must be last

Console.WriteLine(builder.Configuration["Api"]);
// https://api.abc-50.contoso.com
Console.WriteLine(builder.Configuration["Shop"]);
// https://shop.abc-50.contoso.com
```

## Fallbacks

The first value wins: the function, the fallback in code, the fallback in the text, an error.

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("A", "~{none ?? text}"),
    new("B", "~{broken ?? text}"),
    new("C", "~{replaced ?? text}"),
]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("none", ctx => null)
    .AddFunc("broken", ctx => throw new TimeoutException())
    .AddFunc("replaced", ctx => throw new TimeoutException())
    .AddFallback("replaced", ctx => "code")); // must be last

Console.WriteLine(builder.Configuration["A"]);
// text
try
{
    Console.WriteLine(builder.Configuration["B"]);
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Message.Split(" Source:")[0]);
    // B: ~{broken ?? ***} failed with TimeoutException.
}

Console.WriteLine(builder.Configuration["C"]);
// code
```

- `null` is no value. An exception is a failure. `??` replaces only no value.
- A fallback in code also replaces a failure. The log has a warning, and the fallback stays as long as the configuration lives.
- For a function of an extension, write the fallback inside `AddExtension`: `op => op.AddFallback(OnePasswordExtension.Names.OnePass, (ctx, reference) => ...)`.

## Your own function

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Queue", "~{queue(orders, abc-50)}"),
    new("Team", "~{team(sales)}"),
]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("queue", (ctx, name, stand) => $"{name}-{stand}")
    .AddFunc("team", (ctx, name) => name == "retail"
        ? "Robin Poe"
        : throw ctx.Fail("this team is not known.", "use the team retail."))); // must be last

Console.WriteLine(builder.Configuration["Queue"]);
// orders-abc-50
try
{
    Console.WriteLine(builder.Configuration["Team"]);
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Message.Split(" Docs:")[0]);
    // Team: ~{team(sales)} failed: this team is not known. Source: MemoryConfigurationProvider. Fix: use the team retail.
}
```

- `AddFunc` takes 0 to 3 text arguments, `AddFuncAny` takes any number. The number is checked before a function runs.
- A function is synchronous. It can run on several threads. Pass `ctx.CancellationToken` to everything that can wait.
- `ctx.RunCommand("git", "config", "user.name")` returns the output, or `null` when the exit code is not 0. A command that is not found or cannot be started, an output that is not UTF-8 and an output of more than 16 MB are errors, and a `.cmd` or `.bat` file is not started.
- `ctx.Unavailable(problem, fix)` is the same as `ctx.Fail` for a store that this machine cannot use at all, such as a tool that is not installed. Its code is `store-unavailable`.
- A function that asks a person needs `FunctionTimeout = Timeout.InfiniteTimeSpan`. With a limit, an answer that comes later is not used.
- `ctx.Fail(problem, fix)` shows both texts, so they must not have a secret. The message of any other exception is never shown, only its type.

## A package for the company

One method adds everything, and every project calls it:

```csharp
using Contoso.Configuration;
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Main", "Server=~{sql-server};Database=retail-~{stand}")]);
builder.Configuration.AddExpressions(o => o.AddContoso()); // must be last

Console.WriteLine(builder.Configuration["Main"]);
// Server=sql.contoso.com;Database=retail-dev

namespace Contoso.Configuration
{
    public static class ContosoExpressions
    {
        public static ExpressionOptions AddContoso(this ExpressionOptions options) => options
            .AddFunc("sql-server", ctx => "sql.contoso.com")
            .AddFunc("stand", ctx => "dev");
    }
}
```

An extension of your own is needed only when the functions share settings or a context:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Api", "https://~{contoso-host(api)}")]);
builder.Configuration.AddExpressions(o => o
    .AddExtension<ContosoExtension>(contoso => contoso.Domain = "test.contoso.com")); // must be last

Console.WriteLine(builder.Configuration["Api"]);
// https://api.test.contoso.com

public sealed class ContosoExtension : ExpressionExtension<ExpressionContext>
{
    public string Domain { get; set; } = "contoso.com";

    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    protected override void AddBuiltIns() => AddFunc("contoso-host", (ctx, name) => $"{name}.{Domain}");
}
```

Read a setting inside the function, as here: `AddBuiltIns` runs before the callback of `AddExtension`.

## Two functions with one name

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("A", "~{stand} ~{co:stand} ~{old-stand}")]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("stand", ctx => "abc-50")
    .WithSchema("co", x => x.AddFunc("stand", ctx => "dev"))
    .Rename("stand", "old-stand", x => x.AddFunc("stand", ctx => "test"))); // must be last

Console.WriteLine(builder.Configuration["A"]);
// abc-50 dev test
```

`WithSchema` changes every function name inside, `Rename` changes one. Both also change the fallbacks.

## Escape

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("A", "write ~{{stand} to get ~{stand}"),
    new("B", "~{prefix($)}~{a} ~{b} ${stand}"),
]);
builder.Configuration.AddExpressions(o => o.AddFunc("stand", ctx => "abc-50")); // must be last

Console.WriteLine(builder.Configuration["A"]);
// write ~{stand} to get abc-50
Console.WriteLine(builder.Configuration["B"]);
// ~{a} ~{b} abc-50
```

`~{prefix($)}` works only at the first character, and only for this one value.

## The check at the start

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Production"]);
builder.Configuration.AddInMemoryCollection([new("Main", "retail-~{stand}"), new("Queue", "~{stand}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("stand", ctx => "abc-50")); // must be last

var app = builder.Build();
try
{
    app.Configuration.VerifyExpressions();
}
catch (ExpressionException error)
{
    Console.WriteLine(string.Join(", ", error.Keys));
    // Main, Queue
    Console.WriteLine(error.Message.Split(" Local environments:")[0]);
    // Main: ~{stand} is not allowed in the environment 'Production'.
}
```

In `Production` no function runs. One error has all wrong keys, one line for each. The `try` is only for this example: in an application the error stops the start.
