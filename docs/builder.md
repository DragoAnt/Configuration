# Without a host

This page is for a program that has no application builder, such as a tool or a test. An application with `WebApplication.CreateBuilder` or `Host.CreateApplicationBuilder` calls [`AddConfigurationExpressions`](host.md).

`AddExpressions` works with every `IConfigurationBuilder`, so the examples here use a `ConfigurationBuilder`:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Database", "retail-~{stand}")])
    .AddExpressions(ExpressionMode.Expand, o =>
    {
        o.ContentRoot = AppContext.BaseDirectory;
        o.AddFunc("stand", _ => "abc-50");
    })
    .Build();

configuration.VerifyExpressions();
Console.WriteLine(configuration["Database"]);
// retail-abc-50
```

What a host does for you, you do here:

| With a host | Without a host |
| --- | --- |
| the environment chooses the mode | you pass [`ExpressionMode.Expand` or `ExpressionMode.Reject`](environments.md#modes) |
| the content root is known | set `o.ContentRoot` when you use Git or a relative path |
| all values are checked at the start | call `VerifyExpressions()` |
| the log is the log of the host | set [`o.LoggerFactory`](logging.md#without-a-host) |

## Verify

`VerifyExpressions()` reads all values once and throws one error with every wrong key:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("A", "~{none}"), new("B", "~{stand}"), new("C", "~{none}")])
    .AddExpressions(ExpressionMode.Expand, o => o
        .AddFunc("stand", _ => "abc-50")
        .AddFunc("none", _ => null))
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
- An unknown key in the section `ConfigurationExpressions` is an error too, and with `ExpressionMode.Expand` also a variable that nobody uses. See [Check of the names](variables.md#check-of-the-names).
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
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("password", (ctx, name) => null))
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
    .AddExpressions(ExpressionMode.Expand, o => o.UsePresets())
    .Build();
```

- In a real tool the first source is your settings file.
- **Double the `~{` in a text that a person typed.** `typed.Replace("~{", "~{{")` makes `~{{` of it, and the value has `~{` again. Without it, the text could run a function.
- Each configuration has its own results. The functions of one do not run for the other, and a password that both need is read twice.
- To change the environment, build a new configuration. To check one before you use it, call [`FindExpressionMistakes`](#find-the-mistakes).

## Call it once and last

The expressions work for the sources that are added before them. So call `AddExpressions` once, after the last source.

A second call is allowed. It adds functions and formats, and the expressions then also work for the sources that were added in between. `AddExpressions(_ => { })`, without a mode, keeps the mode of the first call; otherwise the mode of the last call counts for all values. A setting such as `o.FunctionTimeout` or `o.UseTextFormats` keeps its value until a call changes it, and then it counts for all values too. When a call throws, nothing of it is added.

**Register before other threads read.** Finish all calls before the configuration is used on more than one thread. The list of functions has no lock, so a call at the same time as a read is not safe. Reads on many threads are fine: a function still runs once.

## Sources that come later

A source that is added after the expressions is not replaced:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Plain", "~{stand}"), new("Raw", "x")])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"))
    .AddInMemoryCollection([new("Plain", "from a test"), new("Raw", "~{stand}")])
    .Build();

Console.WriteLine(configuration["Plain"]);
// from a test
Console.WriteLine(configuration["Raw"]);
// ~{stand}
```

- A later **plain value** wins, and the function does not run. That is useful in a test.
- A later **expression** comes back as raw text. The start of a host and `VerifyExpressions()` report it as an [error](errors.md#later-source). Without one of them nobody does.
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
| `ConfigurationManager`, `WebApplication.CreateBuilder`, `Host.CreateApplicationBuilder` | at the start of the host, in `VerifyExpressions()`, and at the first read of a value after the source came |

- With `ConfigurationManager`, a read of a key that the later source has does not reach the expressions, so this read gives the value. The check at the start finds the source anyway.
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
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"))
    .Build();

Console.WriteLine(configuration["Database"]);
// retail-abc-50
```

When both have expressions, the outer one reads the results of the inner one again. The text `~{{stand}` becomes `~{stand}` in the inner one, and the outer one runs it. A password that contains `~{` is read as an expression too.

## Stream sources

A stream, for example from `AddJsonStream`, can be read only once. A second call works with it, because no source is loaded again.
