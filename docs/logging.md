# Logging

To see every replaced expression, set the level `Debug` for one category:

```jsonc
{
  "Logging": {
    "LogLevel": {
      "DragoAnt.Configuration.Expressions": "Debug"
    }
  }
}
```

The log then has entries like these:

```text
Database: replaced ~{branch | slug} = feature/abc-50 in 1 ms. Source: JsonConfigurationProvider for 'appsettings.Development.json' (Optional)
ConnectionStrings:Main: replaced ~{1pass(op://dev/retail/password) | conn} in 812 ms. Source: JsonConfigurationProvider for 'appsettings.Development.json' (Optional)
Expressions were replaced in 2 values. Functions ran 2 times and took 813 ms.
```

## Entries

| Level | Id | When | What it has |
| --- | --- | --- | --- |
| Debug | 1 | an expression was replaced | key, expression, source, time when the function ran |
| Information | 2 | the check at the start is done without an error | number of values and calls, total time |
| Warning | 3 | a fallback replaced a failure | key, expression, which fallback, why |
| Warning | 4 | the log has too many entries | which entries are not written any more |
| Error | 5 | a source was added after the expressions, with [`o.MustBeLast`](builder.md#must-be-last) | each later source, and how to fix it |
| Critical | 6 | a mistake stops the start of the host | all mistakes, with the text of the exception |
| Information | 7 | an expression computes the name of a variable, so [unused variables](variables.md#check-of-the-names) are not looked for | the key of the first such expression |
| Information | 8 | an [environment variable that is not yours](containers.md#environment-variables-that-are-not-yours) has an expression with a known function, and it was not replaced | the key, never the value, and how to have it replaced |

- Each expression is logged once for each key.
- The result in an entry is the one of the function, before a format such as `slug`.
- An entry without a time used a result that was already there.
- At most 10,000 replaced expressions and 1,000 fallback warnings are written.
- Configuration is read before logging exists. The entries wait in memory and are written when the host starts. Later entries are written at once.

## A failed start

When the check at the start finds mistakes, it writes one entry with the level `Critical` and then throws. The text is the text of the exception, one line for each mistake. A structured log also gets the parts:

| Property | What it has |
| --- | --- |
| `Count` | the number of mistakes |
| `Code1`, `Code2`, ... | the [id of the mistake](errors.md#read-an-error), such as `no-value` |
| `Key1`, `Key2`, ... | the configuration key; null when the mistake is not in a value |
| `Source1`, `Source2`, ... | the source with the text; null when there is none |
| `Docs1`, `Docs2`, ... | the link to the section of the error |

- The entry has no value, no result and no quoted argument.
- An error in the registration, or one that comes from `Build` of the host, comes before there is a log. Then only the exception has the text. This is often so with `o.MustBeLast`. With `ConfigurationBuilder` you see its entry 5 only with `o.LoggerFactory`.
- An error at a later read is only an exception.
- `VerifyExpressions()` only throws. It does not write the entry 6.

## Results

**A result is not in the log**, unless its extension says that its results are not secret. Of the built-in extensions only Git does this. So the log shows the branch, but no password, no file and no environment variable. The results of `config`, `var`, `preset` and of a function of `o.AddFunc` are never in the log, because they have no extension.

For your own extension, override `ShowsResults`:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.AddConfigurationExpressions(o => o.AddExtension<ContosoExtension>());

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50

public sealed class ContosoExtension : ExpressionExtension<ExpressionContext>
{
    protected override bool ShowsResults => true;

    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    protected override void AddBuiltIns() => AddFunc("stand", _ => "abc-50");
}
```

This also counts for functions that a project adds to the extension in the callback of `AddExtension`. So do not add a function with a secret to the Git extension.

The result stays hidden when an argument is quoted or has an expression inside, when the function reads a setting that has an expression, and when the value came from a fallback.

A quoted argument and a fallback are always shown as `***`: `~{stand(***) ?? ***}`. Text without quotes is shown as it is, so a secret does not belong there.

## Without a host

A program [without a host](builder.md) has no log that the library can find, so give it yourself. Without it the entries stay in memory:

<!-- no-run: needs the package Microsoft.Extensions.Logging.Console -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

using var loggerFactory = LoggerFactory.Create(logging => logging
    .SetMinimumLevel(LogLevel.Debug)
    .AddConsole());

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Database", "retail-~{stand}")])
    .AddExpressions(ExpressionMode.Expand, o =>
    {
        o.LoggerFactory = loggerFactory;
        o.AddFunc("stand", _ => "abc-50");
    })
    .Build();

_ = configuration["Database"];
```

On a host, `o.LoggerFactory` wins over the log of the host. A log that throws does not break a read.
