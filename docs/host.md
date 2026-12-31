# The second way: the call on the host

The main way is [`AddExpressions` on the configuration builder](builder.md). `AddConfigurationExpressions` on the host builder does the same, and adds two things:

- a [check at the start of the host](#the-check-at-the-start), so you do not call `VerifyExpressions()`,
- the [log of the host](logging.md), so you do not set `o.LoggerFactory`.

Call it after the last configuration source. This program needs the package `Microsoft.Extensions.Hosting`. It sets the environment in the code, so that you see a replaced value. In your application, write `args` there:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.AddConfigurationExpressions(o => o.AddFunc("stand", _ => "abc-50")); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
```

A value is replaced as soon as you add the expressions. A read before the call gives the raw text.

It works with three builders:

| Builder | Where to call it |
| --- | --- |
| `Host.CreateApplicationBuilder(args)` | its own statement, as above, or [in one chain](#in-one-chain) |
| `WebApplication.CreateBuilder(args)` | its own statement, or [in one chain](#in-one-chain) |
| `Host.CreateDefaultBuilder(args)` | in the chain, after `ConfigureAppConfiguration`, as [below](#hostcreatedefaultbuilder) |

## In one chain

The call returns the builder with its own type. So when you add no other source and no service, `Build` can follow at once:

```csharp
using DragoAnt.Configuration.Expressions;

var app = WebApplication.CreateBuilder(["--environment=Development", "--Database=retail-~{stand}"])
    .AddConfigurationExpressions(o => o.AddFunc("stand", _ => "abc-50")) // must be last
    .Build();

Console.WriteLine(app.Configuration["Database"]);
// retail-abc-50
```

## Host.CreateDefaultBuilder

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using var host = Host.CreateDefaultBuilder(args)
    .UseEnvironment("Development")
    .ConfigureAppConfiguration(configuration => configuration
        .AddInMemoryCollection([new("Database", "retail-~{stand}")]))
    .AddConfigurationExpressions(o => o.AddFunc("stand", _ => "abc-50")) // must be last
    .Build();

Console.WriteLine(host.Services.GetRequiredService<IConfiguration>()["Database"]);
// retail-abc-50
```

Here your callback runs in `Build`, not in the call. So a mistake in it, for example a name that is used twice, is an error in `Build`.

## What the call does

1. It takes the environment from the host and chooses the [mode](environments.md#modes).
2. It takes the [content root](environments.md#content-root) from the host, if you do not set one.
3. It adds the expressions after all sources that are there now.
4. It adds a check to the start of the host.
5. It gives the log of the host to the expressions, when the host starts.

`AddExpressions` on the configuration builder does the first three too.

**Both calls in one application** work together, in any order. There is one check, and when the two find different environments, the stricter one counts: an expression is replaced only when both are local. An earlier `AddExpressions(ExpressionMode.Reject, ...)` stays strict too.

## The check at the start

When the host starts, all values are read once, before any hosted service starts. All mistakes come in one `ExpressionException`, one line for each. The log gets the same text in [one entry](logging.md#a-failed-start) with the level `Critical`. [Read an error](errors.md#read-an-error) shows what a program can read from the exception.

- The functions for all values run at this moment. So 1Password asks at the start, not later.
- In `Development`, an unknown function, a missing value or a store that does not answer stops the start.
- In every other environment, an expression in a value that counts stops the start.
- The check runs before the validation of options and before the constructors of your hosted services, so they do not hide other mistakes.
- An unknown key in the section `ConfigurationExpressions` stops the start, because it is often a typo. In a local environment a variable that nobody uses does so too. See [Check of the names](variables.md#check-of-the-names).
- Of the [presets](presets.md), only the values of the chosen one are checked. The names of the variables are checked in all of them.
- An environment variable that nothing in the application names, such as a commit message in CI, is plain text and is not checked. See [Environment variables that are not yours](containers.md#environment-variables-that-are-not-yours).

A host that is built but never started has no check. [`VerifyExpressions()`](builder.md#verify) is the same check at the place where you call it, without an entry in the log.

## Call it a second time

A second call adds functions and formats, and the expressions then also work for the sources that were added in between. The environment and the mode are decided again. A setting keeps its value until a call changes it, and then it counts for all values: `o.UseTextFormats = false` in the second call also removes these [formats](formats.md#switch-the-standard-formats-off) from the values of the first.

No source is loaded again. Values that you set in code, for example with `builder.Configuration["key"]` or `UseUrls`, stay.

## A later source

A source that is added after the call is fine when it has plain values. The later value wins, and the function for the earlier one does not run. Tests use this, see [Testing](testing.md).

A later source with an expression is an [error at the start](errors.md#later-source). Add it before the call, or call `AddConfigurationExpressions` again after it.

With [`o.MustBeLast = true`](builder.md#must-be-last), every later source is an error, also one with plain values.

## A loaded file

When a settings file changes and .NET loads it again, the new text is replaced at the next read, also in `IOptionsMonitor`. The results of functions stay: the store is not asked again for the same reference, and the branch does not change.

A mistake in the new text is an error when the key is read, because the check runs only at the start.
