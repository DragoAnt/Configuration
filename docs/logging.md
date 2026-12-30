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
Database: replaced ~{branch} = feature/abc-50 in 1 ms. Source: JsonConfigurationProvider for 'appsettings.Development.json' (Optional)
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

- Each expression is logged once for each key.
- An entry without a time used a result that was already there.
- At most 10,000 replaced expressions and 1,000 fallback warnings are written.
- A mistake is an exception, and the library does not log it. The only one with a line in the log is the entry 5. With `ConfigurationBuilder` its error comes from `Build`, before the host has a log, so there you see the line only with `o.LoggerFactory`.
- Configuration is read before logging exists. The entries wait in memory and are written when the host starts. Later entries are written at once.

## Results

**A result is not in the log**, unless its extension says that its results are not secret. Of the built-in extensions only Git does this. So the log shows the branch, but no password, no file and no environment variable.

For your own extension, override `ShowsResults`:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Database", "retail-~{stand}")])
    .AddExpressions(ExpressionMode.Expand, o => o.AddExtension<ContosoExtension>())
    .Build();

Console.WriteLine(configuration["Database"]);
// retail-abc-50

public sealed class ContosoExtension : ExpressionExtension<ExpressionContext>
{
    protected override bool ShowsResults => true;

    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    protected override void AddBuiltInFunctions() => AddFunc("stand", _ => "abc-50");
}
```

This also counts for functions that a project adds to the extension in the callback of `AddExtension`. So do not add a function with a secret to the Git extension.

The result stays hidden when an argument is quoted or has an expression inside, and when the value came from a fallback.

A quoted argument and a fallback are always shown as `***`: `~{stand(***) ?? ***}`. Text without quotes is shown as it is, so a secret does not belong there.

## Without a host

Give the log yourself. Without it the entries stay in memory:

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
