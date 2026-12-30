# Syntax

An expression starts with `~{` and ends with `}`. A value can have several, with text around them:

```jsonc
{
  "Simple": "~{branch}",
  "Arguments": "~{vault(app/db, password)}",
  "Fallback": "~{env(DB_NAME) ?? dev}",
  "Format": "Password=~{env(DB_PWD) | conn}",
  "Schema": "~{co:stand}",
  "Nested": "~{1pass(op://~{branch}/db/password)}",
  "Quoted": "~{file('keys/a, b.txt')}"
}
```

## Grammar

```text
expression = "~{" [schema ":"] name [ "(" [argument *("," argument)] ")" ]
             [ "??" argument ] *( "|" format ) "}"
name, schema, format = letters a-z, digits and single "-" between them
argument = bare text, which can contain expressions
         | 'quoted text', with '' for a quote
bare text = not empty, without , ( ) { } ' | and ??
```

- Expressions work in values, not in keys.
- Spaces between the parts are ignored: `~{ branch }` is `~{branch}`. Spaces inside bare text stay: `~{keyring(contoso, Robin Poe)}`.
- `~{f}` and `~{f()}` are the same: no arguments. An empty text is `''`.
- Up to 8 [formats](formats.md) run from left to right: `~{ticket | lower | conn}`.
- Every text that starts with `~{` must be a correct expression, or it is an [error](errors.md#syntax). You never get the raw text instead, with one exception: [a source that is added later](builder.md#sources-that-come-later).

The part before `:` in `~{co:stand}` is a [schema](functions.md#schemas). The code gives it to the functions of a package:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Schema", "~{co:stand}")])
    .AddExpressions(ExpressionMode.Expand, o => o
        .WithSchema("co", x => x.AddFunc("stand", _ => "abc-50")))
    .Build();

Console.WriteLine(configuration["Schema"]);
// abc-50
```

## Quotes

Put an argument in single quotes when it has a comma, a bracket, a quote, `|` or `??`:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Text", "~{show('a, b (c) it''s')}")])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("show", (_, text) => $"[{text}]"))
    .Build();

Console.WriteLine(configuration["Text"]);
// [a, b (c) it's]
```

Quoted text is literal, so an expression inside quotes is an error. An error and the log show a quoted argument as `***`.

## Nesting

An argument or a fallback can contain an expression:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Argument", "~{show(orders-~{stand})}"),
        new("Fallback", "~{none ?? ~{stand}}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o
        .AddFunc("show", (_, text) => $"[{text}]")
        .AddFunc("stand", _ => "abc-50")
        .AddFunc("none", _ => null))
    .Build();

Console.WriteLine(configuration["Argument"]);
// [orders-abc-50]
Console.WriteLine(configuration["Fallback"]);
// abc-50
```

- Up to 16 levels are allowed.
- When an inner expression has no value, the whole expression is an error. The outer `??` does not help. Give the inner one its own: `~{show(~{none ?? dev})}`.
- A fallback that is not needed does not run. Its names are still checked.

## Read another key

`config` is built in. It reads another key, with its expressions replaced:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Shop:Domain", "~{stand}.contoso.example"),
        new("Api", "https://api.~{config(Shop:Domain)}"),
        new("Port", "~{config(Shop:Port) ?? 5000}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"))
    .Build();

Console.WriteLine(configuration["Api"]);
// https://api.abc-50.contoso.example
Console.WriteLine(configuration["Port"]);
// 5000
```

- Two keys that read each other are an [error](errors.md#cycle) that shows the path.
- A key can read a key that reads the next one. Such a chain has at most 32 expressions inside of each other, or it is an [error](errors.md#config-chain).
- `??` helps for a missing key, not for a key with a wrong value.
- A source that is added after the expressions can also have a value for the key. Read [Without a host](builder.md#sources-that-come-later) before you use this.

## Variables

`~{var(Domain)}` is the short form of `~{config(ConfigurationExpressions:Vars:Domain)}`. Put a value that many settings need into the section `ConfigurationExpressions:Vars`:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("ConfigurationExpressions:Vars:Domain", "~{stand}.contoso.example"),
        new("ConfigurationExpressions:Vars:Db:Host", "db.~{var(Domain)}"),
        new("Api", "https://api.~{var(Domain)}"),
        new("Main", "Server=~{var(Db:Host)};Database=~{var(Db:Name) ?? retail}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"))
    .Build();

Console.WriteLine(configuration["Api"]);
// https://api.abc-50.contoso.example
Console.WriteLine(configuration["Main"]);
// Server=db.abc-50.contoso.example;Database=retail
```

- All rules of `config` count for `var` too.
- An empty name is an [error](errors.md#empty-variable-name).
- A variable is a normal key. The start of the host checks it, also when nobody uses it.

[Write a value once](quickstart.md#write-a-value-once) shows it with a password and a change for one machine.

## The section of the package

Everything that the package reads for itself is in one section, `ConfigurationExpressions`:

| Key | What it is |
| --- | --- |
| `ConfigurationExpressions:Vars` | the [variables](#variables) |
| `ConfigurationExpressions:Presets` | the [presets](presets.md), by name |
| `ConfigurationExpressions:Preset` | the name of the chosen preset, with `o.UsePresets()` |
| `ConfigurationExpressions:GitBranch` | the [branch](containers.md#give-the-branch), where there is no repository |

As an environment variable, write `__` for `:`, for example `ConfigurationExpressions__GitBranch`.

An application can give the section another name. It is set only in the code, because it decides where the configuration is read:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("ContosoExpressions:Vars:Domain", "contoso.example"),
        new("Api", "https://api.~{var(Domain)}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.SectionName = "ContosoExpressions")
    .Build();

Console.WriteLine(configuration["Api"]);
// https://api.contoso.example
```

- All keys of the table move together. The old section is then a section of your application like any other.
- A name with `:` is a section inside of another one, such as `Contoso:Expressions`. An empty name, or one with an empty part, is an [error](errors.md#section-name).
- An [extension](extensions.md#choose-the-section) can choose the name for its applications.

## Write the text itself

`~{{` is the text `~{`:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Help", "write ~{{branch} for ~{stand}")])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"))
    .Build();

Console.WriteLine(configuration["Help"]);
// write ~{branch} for abc-50
```

Only the opening is doubled, not the closing `}`. This works in every environment.

## Another prefix for one value

For a value with many `~{`, choose another prefix at its first character:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Template", "~{prefix($)}~{name} is on ${stand}")])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"))
    .Build();

Console.WriteLine(configuration["Template"]);
// ~{name} is on abc-50
```

- The directive is removed from the result, and it counts for this value only. The whole application has one prefix, `~`.
- The prefix can be one of `! # $ % & * + - . / ; < = > @ ^ _ ~`.
- In this value, `${{` is the text `${`.

## YAML

`~{branch}` needs no quotes in YAML. A single `~` means null there, but `~{` starts a text. This was tested with PyYAML only. Quotes are still a good habit, because a value with `: ` or ` #` needs them:

```yaml
env:
  - name: ConnectionStrings__Main
    value: 'Server=db;Database=~{env(DB_NAME) | conn}'
```

## Shells

**Always put an expression in single quotes.** This works in bash and in PowerShell:

```sh
dotnet run -- --Database '~{branch}'
```

- Without quotes PowerShell reads the braces as code, and the value is broken. This is so for every prefix.
- Without quotes bash also gives a meaning to `(`, `|` and spaces.
- Inside double quotes `~{` stays as it is in both shells, but `$` does not. So a value with the prefix `$` needs single quotes.
- `cmd.exe` has no single quotes. Use double quotes there. This was not tested.

The prefix is `~` for this reason: it stays unchanged in YAML and between quotes in both shells. `$` is replaced in double quotes, and Docker Compose uses it too. `@`, `%`, `&`, `!` and `*` cannot start a value in YAML, and `#` starts a comment.
