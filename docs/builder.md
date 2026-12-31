# The configuration builder

`AddExpressions` adds the expressions to a configuration builder. This is the main way, with and without a host. Call it last, after all sources:

<!-- no-run: needs the settings files of a project and a git repository -->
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
```

Without a host, the project needs the packages `Microsoft.Extensions.Configuration.Json`, `.UserSecrets` and `.EnvironmentVariables`, and the program needs `DOTNET_ENVIRONMENT=Development`. The [quickstart](quickstart.md#a-console-program-without-a-host) has all commands from a new project to the output.

A later plain value is taken as it is. A later expression is an [error](#sources-that-come-later) in `VerifyExpressions()`.

## In an application

`CreateBuilder` has already added the settings files, the user secrets (in `Development`), the environment variables and the command line. So only the last call is left:

<!-- no-run: needs a web host and a git repository -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<GitExtension>()); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", (IConfiguration configuration) => configuration["Database"]);
app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read.

Do not call `AddUserSecrets` again there: a second one would win over the environment variables and the command line.

A worker has the same call. Its host has no `Configuration`, so the check uses the one of the builder, also after `Build()`:

<!-- no-run: starts a host that waits -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<GitExtension>()); // must be last

var host = builder.Build();
builder.Configuration.VerifyExpressions();

host.Run();
```

With `Host.CreateDefaultBuilder(args)`, call `AddExpressions` at the end of the last `ConfigureAppConfiguration`, and check `host.Services.GetRequiredService<IConfiguration>()` after `Build()`.

## What the call finds, and what it does not do

| What | With this call |
| --- | --- |
| the environment | [found](environments.md#which-environment-counts): the one of the host, or without a host the ones in `DOTNET_ENVIRONMENT` and `ASPNETCORE_ENVIRONMENT`, and each that is set must be local. When your program changes the sources or the environment of the host, [say it yourself](environments.md#say-the-environment-yourself) |
| the content root | [found](environments.md#content-root): the one of the host, or without a host the base path of the builder or the current folder |
| a check of all values at the start | **not done**: call `VerifyExpressions()` after `Build()` |
| a log | **not written**: set [`o.LoggerFactory`](logging.md) |

[`AddConfigurationExpressions` on the host builder](host.md) is the second way. It does the same, and adds the check and the log of the host.

## Choose the mode yourself

A tool or a test can decide by itself if expressions are replaced. Then pass an [`ExpressionMode`](environments.md#modes). The environment does not count, and the content root is not looked for. The other examples on this page do this, so that they run the same everywhere:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Database", "retail-~{stand}")])
    .AddExpressions(ExpressionMode.Expand, o =>
    {
        o.ContentRoot = AppContext.BaseDirectory; // only needed for Git or a relative path
        o.AddFunc("stand", _ => "abc-50");
    }) // must be last
    .Build();

configuration.VerifyExpressions();
Console.WriteLine(configuration["Database"]);
// retail-abc-50
```

## Verify

`VerifyExpressions()` reads all values once and throws one error with every wrong key:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("A", "~{none}"), new("B", "~{stand}"), new("C", "~{none}")])
    .AddExpressions(ExpressionMode.Expand, o => o
        .AddFunc("stand", _ => "abc-50")
        .AddFunc("none", _ => null)) // must be last
    .Build();

try
{
    configuration.VerifyExpressions();
}
catch (ExpressionException error)
{
    Console.WriteLine(string.Join(", ", error.Keys));
    // A, C
}
```

- Without this call, a mistake is an error only when its key is read.
- Call it on the root, not on a section.
- It runs the functions of all values. It leaves out [environment variables that are not yours](containers.md#environment-variables-that-are-not-yours).
- It also checks the sources that were added after the expressions.
- An unknown key in the section `ConfigurationExpressions` is an error too, and where expressions are replaced also a variable that nobody uses. See [Check of the names](variables.md#check-of-the-names).
- Of the [presets](presets.md), only the values of the chosen one are checked. The names of the variables are checked in all of them.

## Find the mistakes

`FindExpressionMistakes()` is the same check, but it returns the mistakes and throws nothing. With a section it checks only that part:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Orders:Db", "~{password(orders)}"),
        new("Retail:Db", "~{password(retail)}"),
        new("Retail:Queue", "~{config(Retail:Qeue)}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("password", (ctx, name) => null)) // must be last
    .Build();

foreach (var mistake in configuration.FindExpressionMistakes("Retail"))
    Console.WriteLine($"{mistake.Key}: {mistake.Code}");
// Retail:Db: no-value
// Retail:Queue: key-not-set
Console.WriteLine(configuration.FindExpressionMistakes().Count);
// 3
```

- The section is the key itself and everything below it. The functions of other sections do not run, unless a value of the section reads them. A mistake there has its own key.
- A wrong choice of the [preset](presets.md) is a mistake for every section, because every value needs the preset.
- The check of [unused variables](errors.md#unused-variable) belongs only to the check without a section: a variable that this section does not use can be used by another one.
- A section that does not exist has no mistakes.
- A configuration without expressions is a mistake in the list too, with `Key` null.
- A result and "no value" stay as long as the configuration lives. After somebody has stored a missing value, build a new configuration and check again.

## Several environments in one process

A tool can open several environments at the same time. Build one configuration for each, and put the choice of the [preset](presets.md) into a source in memory. It is the last source before the expressions, so it wins over the files:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var stage = Open("stage", "db-stage");
var feature = Open("feature", "db-~{x}");

Console.WriteLine(stage["Orders"]);
// https://stage.contoso.example/db-stage
Console.WriteLine(feature["Orders"]);
// https://feature.contoso.example/db-~{x}

static IConfigurationRoot Open(string preset, string typed) => new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Orders", "https://~{var(Host)}/~{var(Database)}"),
        new("ConfigurationExpressions:Vars:Database", "db"),
        new("ConfigurationExpressions:Presets:stage:ConfigurationExpressions:Vars:Host", "stage.contoso.example"),
        new("ConfigurationExpressions:Presets:feature:ConfigurationExpressions:Vars:Host", "feature.contoso.example"),
    ])
    .AddInMemoryCollection(
    [
        new("ConfigurationExpressions:Preset", preset),
        new("ConfigurationExpressions:Vars:Database", typed.Replace("~{", "~{{")),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.UsePresets()) // must be last
    .Build();
```

- In a real tool the first source is your settings file.
- **Double the `~{` in a text that a person typed.** `typed.Replace("~{", "~{{")` makes `~{{` of it, and the value has `~{` again. Without it, the text could run a function.
- Each configuration has its own results. The functions of one do not run for the other, and a password that both need is read twice.
- To change the environment, build a new configuration. To check one before you use it, call [`FindExpressionMistakes`](#find-the-mistakes).

## Call it once and last

The expressions work for the sources that are added before them. So call `AddExpressions` once, after the last source.

A second call is allowed. It adds functions and formats, and the expressions then also work for the sources that were added in between. Without a mode, as in `AddExpressions(_ => { })`, it keeps a mode that the first call has passed. Otherwise it looks for the [environment](environments.md#which-environment-counts) again, and the stricter one of the two calls wins, also when the first call was made before the host. With a mode, the mode of the last call counts for all values. A setting such as `o.FunctionTimeout` or `o.UseTextFormats` keeps its value until a call changes it, and then it counts for all values too. When a call throws, nothing of it is added.

**Register before other threads read.** Finish all calls before the configuration is used on more than one thread. The list of functions has no lock, so a call at the same time as a read is not safe. Reads on many threads are fine: a function still runs once.

## Sources that come later

A source that is added after the expressions is not replaced. This program shows the wrong way:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Plain", "~{stand}"), new("Raw", "x")])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"))
    // added later on purpose, to show the wrong way
    .AddInMemoryCollection([new("Plain", "from a test"), new("Raw", "~{stand}")])
    .Build();

Console.WriteLine(configuration["Plain"]);
// from a test
Console.WriteLine(configuration["Raw"]);
// ~{stand}
```

- A later **plain value** wins, and the function does not run. That is useful in a test.
- A later **expression** comes back as raw text when it is read. `VerifyExpressions()` reports it as an [error](errors.md#later-source), and so does the start of a host with [`AddConfigurationExpressions`](host.md). Without one of them nobody does.
- `config(...)` and a later value for its key: `ConfigurationManager` and the builders that use it (`WebApplication.CreateBuilder`, `Host.CreateApplicationBuilder`) read the later value. `ConfigurationBuilder` and `Host.CreateDefaultBuilder` read the earlier one, and the check reports an [error](errors.md#later-override).

With `ConfigurationBuilder`, a source that is inserted **before** the expressions after the call is an [error](errors.md#source-inserted) in `Build`. Call `AddExpressions(_ => { })` after you insert it.

## Must be last

With `o.MustBeLast = true`, a source that was added after the expressions is an [error](errors.md#must-be-last), also when it has only plain values. It is off by default. Turn it on when no later source may change a value without anybody noticing:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var builder = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Database", "retail-~{stand}")])
    .AddExpressions(ExpressionMode.Expand, o =>
    {
        o.MustBeLast = true;
        o.AddFunc("stand", _ => "abc-50");
    })
    // added later on purpose, to show the error
    .AddInMemoryCollection([new("Database", "retail")]);

try
{
    builder.Build();
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Message.Split(" With")[0]);
    // These sources were added after the expressions: MemoryConfigurationProvider.
}

Console.WriteLine(builder.AddExpressions(_ => { }).Build()["Database"]);
// retail
```

A second call after the source makes it right again, as in the last line. The error names each later source, and so does one line in the [log](logging.md#entries).

| Builder | When the error comes |
| --- | --- |
| `ConfigurationBuilder`, `Host.CreateDefaultBuilder` | in `Build` |
| `ConfigurationManager`, `WebApplication.CreateBuilder`, `Host.CreateApplicationBuilder` | in `VerifyExpressions()`, at the first read of a value after the source came, and at the start of a host with [`AddConfigurationExpressions`](host.md) |

- With `ConfigurationManager`, a read of a key that the later source has does not reach the expressions, so this read gives the value. `VerifyExpressions()` finds the source anyway.
- To name a source, `Build` of `ConfigurationBuilder` makes its provider once, without loading it.
- A test that puts values over the expressions adds a later source on purpose. See [Testing](testing.md#an-application-with-mustbelast).

## Code that looks for a source

With `ConfigurationBuilder` and `Host.CreateDefaultBuilder`, the call puts each source before it into a wrapper. Code that looks for a source after the call finds nothing, and there is no error:

- `builder.Sources.OfType<JsonConfigurationSource>()` is empty.
- `builder.Sources.Remove(source)` removes nothing.

Run such code before the call. `ConfigurationManager`, and the builders that use it, keep the sources as they are.

## Chained configurations

`AddConfiguration(inner)` puts one configuration into another. **Only one of the two may have expressions.** Add them to the outer one, it also replaces the values of the inner one:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var inner = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Database", "retail-~{stand}")])
    .Build();

var configuration = new ConfigurationBuilder()
    .AddConfiguration(inner)
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50")) // must be last
    .Build();

Console.WriteLine(configuration["Database"]);
// retail-abc-50
```

When both have expressions, the outer one reads the results of the inner one again. The text `~{{stand}` becomes `~{stand}` in the inner one, and the outer one runs it. A password that contains `~{` is read as an expression too.

## Stream sources

A stream, for example from `AddJsonStream`, can be read only once. A second call works with it, because no source is loaded again.
