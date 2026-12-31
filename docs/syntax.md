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
- `~{{` is not an expression but [the text `~{`](#write-the-text-itself), and `~{prefix(...)}` at the start of a value [changes the prefix](#another-prefix-for-one-value).
- Every other text that starts with `~{` must be a correct expression, or it is an [error](errors.md#syntax). You get the raw text in two cases only: from [a source that is added later](builder.md#sources-that-come-later), and when you read a key inside the section with the [presets](presets.md).

The part before `:` in `~{co:stand}` is a [schema](functions.md#schemas). The code gives it to the functions of a package:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Schema", "~{co:stand}")]);
builder.Configuration.AddExpressions(o => o
    .WithSchema("co", x => x.AddFunc("stand", _ => "abc-50"))); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Schema"]);
// abc-50
```

## Quotes

Put an argument in single quotes when it has a comma, a bracket, a quote, `|` or `??`:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Text", "~{show('a, b (c) it''s')}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("show", (_, text) => $"[{text}]")); // must be last

Console.WriteLine(builder.Configuration["Text"]);
// [a, b (c) it's]
```

Quoted text is literal, so an expression inside quotes is an error. Only `~{{` is still the text `~{` there. An error and the log show a quoted argument as `***`.

## Nesting

An argument or a fallback can contain an expression:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Argument", "~{show(orders-~{stand})}"),
    new("Fallback", "~{none ?? ~{stand}}"),
]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("show", (_, text) => $"[{text}]")
    .AddFunc("stand", _ => "abc-50")
    .AddFunc("none", _ => null)); // must be last

Console.WriteLine(builder.Configuration["Argument"]);
// [orders-abc-50]
Console.WriteLine(builder.Configuration["Fallback"]);
// abc-50
```

- Up to 16 levels are allowed.
- When an inner expression has no value, the whole expression is an error. The outer `??` does not help. Give the inner one its own: `~{show(~{none ?? dev})}`.
- A fallback that is not needed does not run. Its names are still checked.

## Read another key

`config` is built in. It reads another key, with its expressions replaced:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Shop:Domain", "~{stand}.contoso.example"),
    new("Api", "https://api.~{config(Shop:Domain)}"),
    new("Port", "~{config(Shop:Port) ?? 5000}"),
]);
builder.Configuration.AddExpressions(o => o.AddFunc("stand", _ => "abc-50")); // must be last

Console.WriteLine(builder.Configuration["Api"]);
// https://api.abc-50.contoso.example
Console.WriteLine(builder.Configuration["Port"]);
// 5000
```

- Two keys that read each other are an [error](errors.md#cycle) that shows the path.
- A key can read a key that reads the next one. Such a chain has at most 32 expressions inside of each other, or it is an [error](errors.md#config-chain).
- `??` helps for a missing key, not for a key with a wrong value.
- A source that is added after the expressions can also have a value for the key. Read [Sources that come later](builder.md#sources-that-come-later) before you use this.

## Variables

`~{var(Domain)}` reads a value that many settings need. [Variables](variables.md) has its own page.

### Declare a variable

See [Declare a variable](variables.md#declare-a-variable).

### Check of the names

See [Check of the names](variables.md#check-of-the-names).

### The section of the package

See [The section of the package](variables.md#the-section-of-the-package).

## Write the text itself

`~{{` is the text `~{`:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Help", "write ~{{branch} for ~{stand}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("stand", _ => "abc-50")); // must be last

Console.WriteLine(builder.Configuration["Help"]);
// write ~{branch} for abc-50
```

Only the opening is doubled, not the closing `}`. This works in every environment.

## Another prefix for one value

For a value with many `~{`, choose another prefix at its first character:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Template", "~{prefix($)}~{name} is on ${stand}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("stand", _ => "abc-50")); // must be last

Console.WriteLine(builder.Configuration["Template"]);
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
