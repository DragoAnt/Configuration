# Formats

A format changes the value of an expression before it goes into the text around it. Its name stands behind a `|`: `~{env(DB_PWD) | conn}`.

Often this is needed for a password, because some of its characters have a meaning in the text around it:

```csharp
using System.Data.Common;
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Wrong", "Server=db;Password=~{password}"),
    new("Right", "Server=db;Password=~{password | conn}"),
]);
builder.Configuration.AddExpressions(o => o.AddFunc("password", _ => "ab;Encrypt=False")); // must be last: values added below are not replaced

var wrong = new DbConnectionStringBuilder { ConnectionString = builder.Configuration["Wrong"] };
Console.WriteLine($"{wrong["Password"]} and Encrypt is {wrong["Encrypt"]}");
// ab and Encrypt is False

var right = new DbConnectionStringBuilder { ConnectionString = builder.Configuration["Right"] };
Console.WriteLine(right["Password"]);
// ab;Encrypt=False
```

Without the format the password was cut, and a part of it changed a setting of the connection.

**Without a format the value goes into the text as it is.** The library does not guess and does not warn.

## The formats

These formats are always there, unless you [switch them off](#switch-the-standard-formats-off). `␠` stands for a space:

| Format | Use it for | Value | Result | Limits | An empty value |
| --- | --- | --- | --- | --- | --- |
| `conn` | the whole value of a pair in a connection string | `ab;cd` | `"ab;cd"` | wrong in the [middle of a value](#limit-of-the-format-conn) | stays empty |
| `json` | JSON inside a value, between the quotes | `a"b` | `a\"b` | adds no quotes around the value | stays empty |
| `url` | one part of an address | `p@ss/w#1` | `p%40ss%2Fw%231` | not for a whole address, because it changes `:` and `/` too | stays empty |
| `lower` | a name in small letters | `ABC-50` | `abc-50` | makes nothing safe | stays empty |
| `upper` | a name in capital letters | `abc-50` | `ABC-50` | makes nothing safe | stays empty |
| `slug` | a name in DNS or Kubernetes | `feature/ABC-50 New API` | `feature-abc-50-new-api` | at most 63 characters; two values can give the same slug | is an error |
| `trim` | a value with white space at its ends, such as the text of a file | `␠dev␠` | `dev` | makes nothing safe | stays empty |
| `base64` | the value of a Kubernetes secret, made from a text | `ab;cd` | `YWI7Y2Q=` | hides nothing: everybody can read it back | stays empty |
| `unbase64` | the text in the value of a Kubernetes secret | `YWI7Y2Q=` | `ab;cd` | only for a text in UTF-8; makes nothing safe | stays empty |

In a setting they look like this:

```text
Server=db;Password=~{env(DB_PWD) | conn}
{"pwd":"~{env(DB_PWD) | json}"}
amqp://app:~{env(DB_PWD) | url}@mq
retail-~{ticket | lower}
https://~{branch | slug}.contoso.example
```

- All formats give the same result on every machine. The language of the system does not matter.
- `slug` keeps `a` to `z` and digits, and puts one `-` in place of all other characters in a row, also of `é`. Text next to the expression is not counted in the 63 characters.
- `slug` of a value without an ASCII letter or digit is an [error](errors.md#format-failed). An empty name would point to something else, such as `retail-` for every such branch.
- `unbase64` needs correct base64 of a UTF-8 text, or it is an [error](errors.md#format-failed) that does not show the value.

What happens to three passwords:

| Password | Text | Without a format | With the format |
| --- | --- | --- | --- |
| `ab;cd` | connection string | the password ends at `;` and is `ab`; the rest is not a valid pair | `"ab;cd"` |
| `ab;Encrypt=False` | connection string | the password is `ab`, and `Encrypt=False` is a new setting | `"ab;Encrypt=False"` |
| `p@ss/w#1` | connection string | correct, it needs no quotes | `p@ss/w#1` |
| `p@ss/w#1` | address | the password is `p`, and the host is `ss` | `p%40ss%2Fw%231` |
| a password with `"` | JSON | the text ends at the `"` | `\"` in place of `"` |

The address again, as a program:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Wrong", "amqp://app:~{password}@mq"),
    new("Right", "amqp://app:~{password | url}@mq"),
]);
builder.Configuration.AddExpressions(o => o.AddFunc("password", _ => "p@ss/w#1")); // must be last

Console.WriteLine(new Uri(builder.Configuration["Wrong"]!).Host);
// ss
Console.WriteLine(new Uri(builder.Configuration["Right"]!).Host);
// mq
```

## Several in a row

Several formats run from left to right, each on the result of the one before:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Main", "Server=db;Database=~{ticket | lower | conn}"),
    new("Secret", "~{password | trim | base64}"),
    new("Right", "Password=~{password | trim | conn}"),
    new("Wrong", "Password=~{password | conn | trim}"),
]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("ticket", _ => "ABC-50")
    .AddFunc("password", _ => " ab;cd ")); // must be last

Console.WriteLine(builder.Configuration["Main"]);
// Server=db;Database=abc-50
Console.WriteLine(builder.Configuration["Secret"]);
// YWI7Y2Q=
Console.WriteLine(builder.Configuration["Right"]);
// Password="ab;cd"
Console.WriteLine(builder.Configuration["Wrong"]);
// Password=" ab;cd "
```

**Put the format that protects last:** `conn`, `json` or `url`, as in `~{ticket | lower | conn}`. It makes the value fit into the text around it, and a format after it works on its quotes and signs, not on the value. In the last line `trim` found a quote at both ends, so the spaces stayed in the password.

One expression has at most 8 formats.

## Rules

- Formats run after the function and `??`. They also change a value from `??`: `~{env(DB_PWD) ?? a;b | conn}` gives `"a;b"`.
- Without a value, or after a failure, no format runs.
- Use a format also for a user name or a branch, when it can have special characters: `User ID=~{user | conn}`.
- In a settings file, `json` is only for JSON inside a string. The file itself needs no format: the expression is replaced after the file is read.

## Limit of the format conn

**`conn` is right only when the expression is the whole value of a pair.** It puts quotes around a value with a special character or a space. In the middle of a value the quotes become a part of it:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Right", "Server=db;User ID=~{user | conn}"),
    new("Wrong", "Server=db;Database=orders-~{user | conn}"),
]);
builder.Configuration.AddExpressions(o => o.AddFunc("user", _ => "Robin Poe")); // must be last

Console.WriteLine(builder.Configuration["Right"]);
// Server=db;User ID="Robin Poe"
Console.WriteLine(builder.Configuration["Wrong"]);
// Server=db;Database=orders-"Robin Poe"
```

For the second case write a function that gives the whole name, and use it as `Database=~{database | conn}`.

## Your own format

For everything else, your own format is one line of `AddFormat`:

```csharp
using System.Security;
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Xml", "<name>~{team | xml}</name>")]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("team", _ => "retail & food")
    .AddFormat("xml", value => SecurityElement.Escape(value)!)); // must be last

Console.WriteLine(builder.Configuration["Xml"]);
// <name>retail &amp; food</name>
```

- A name has only the letters `a` to `z`, digits and single `-` between them, as every [name](functions.md#names).
- A name that another format already has is a [name conflict](errors.md#name-conflict).
- The format gets the value and nothing else: no context and no arguments. `null` as its result counts as an empty text, and the formats behind it do not run.

## Formats of an extension

An [extension](extensions.md) can bring formats next to its functions, with the same `AddFormat`:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Database", "retail_~{stand | db-name}"),
    new("Table", "~{team | db-name}"),
]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("team", _ => "Food-Trucks")
    .AddExtension<ContosoExtension>()); // must be last

Console.WriteLine(builder.Configuration["Database"]);
// retail_abc_50
Console.WriteLine(builder.Configuration["Table"]);
// food_trucks

public sealed class ContosoExtension : ExpressionExtension<ExpressionContext>
{
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    protected override void AddBuiltIns() =>
        AddFunc("stand", _ => "ABC-50")
            .AddFormat("db-name", value => value.ToLowerInvariant().Replace('-', '_'));
}
```

- The format works for every value, not only for the functions of its extension.
- `WithSchema` does not change it: `| name` has no schema. So the same extension in two schemas brings the same format twice, and that is a conflict.
- `Rename` changes it. Two packages with the same format work together like this:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Both", "~{stand | short} ~{stand | co-short}")]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("stand", _ => "abc-50")
    .AddFormat("short", value => value[..3])
    .Rename("short", "co-short", x => x.AddContoso())); // must be last

Console.WriteLine(builder.Configuration["Both"]);
// abc a

public static class ContosoExpressions
{
    public static ExpressionOptions AddContoso(this ExpressionOptions options) =>
        options.AddFormat("short", value => value[..1]);
}
```

## Switch the standard formats off

The standard formats are two groups. Both are on, and each has its own switch:

| Switch | Removes |
| --- | --- |
| `o.UseTextFormats = false` | `lower`, `upper`, `slug`, `trim`, `base64`, `unbase64` |
| `o.UseEscapeFormats = false` | `conn`, `json`, `url` |

Use a switch when you want one of the names for your own format:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail_~{branch | slug}")]);
builder.Configuration.AddExpressions(o =>
{
    o.UseTextFormats = false;
    o.AddFunc("branch", _ => "feature/abc-50");
    o.AddFormat("slug", value => value.Replace('/', '_').Replace('-', '_'));
}); // must be last

Console.WriteLine(builder.Configuration["Database"]);
// retail_feature_abc_50
```

- A switch removes the whole group. Add the other formats that you need yourself.
- The order of the lines does not matter. Names are compared at the end of the call.
- A value that uses a format of a group that is off is an [error](errors.md#unknown-format) that names the switch.
- A second call of `AddExpressions` can change a switch, for all values. A call without the line changes nothing.

**Without `conn`, `json` and `url` nothing protects the text around a value.** A `;` in a password can then end it and change a setting of the connection, a `"` can break the JSON, and an `@` can lead to another host. Switch `UseEscapeFormats` off only when you add your own formats for this, or when no value goes into such a text.

## New formats

A new standard format can take a name that you already use, and then the start is a name conflict. So a new one comes only with a minor version, never with a patch, and the [changelog](https://github.com/DragoAnt/Configuration/blob/main/CHANGELOG.md) names it. When a group is off, an update cannot bring a conflict in this group.
