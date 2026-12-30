# Special characters

A password can have characters with a meaning in the text around it. A format at the end of the expression makes the value safe:

```csharp
using System.Data.Common;
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Wrong", "Server=db;Password=~{password}"),
        new("Right", "Server=db;Password=~{password | conn}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("password", _ => "ab;Encrypt=False"))
    .Build();

var wrong = new DbConnectionStringBuilder { ConnectionString = configuration["Wrong"] };
Console.WriteLine($"{wrong["Password"]} and Encrypt is {wrong["Encrypt"]}");
// ab and Encrypt is False

var right = new DbConnectionStringBuilder { ConnectionString = configuration["Right"] };
Console.WriteLine(right["Password"]);
// ab;Encrypt=False
```

Without the format the password was cut, and a part of it changed a setting of the connection.

**Without a format the value goes into the text as it is.** The library does not guess and does not warn.

## The formats

| Format | Use it in |
| --- | --- |
| `conn` | a connection string |
| `json` | JSON inside a value, between the quotes |
| `url` | a part of an address |
| `lower`, `upper` | a name that needs small or capital letters, such as a database name with a [ticket](git.md#ticket) |
| `slug` | a name in DNS or Kubernetes: only `a` to `z`, digits and single `-`, at most 63 characters |
| `base64` | the value of a Kubernetes secret, made from a text |
| `unbase64` | the text in the value of a Kubernetes secret |
| `trim` | a value with white space at its ends, such as the text of a file |

```text
Server=db;Password=~{env(DB_PWD) | conn}
{"pwd":"~{env(DB_PWD) | json}"}
amqp://app:~{env(DB_PWD) | url}@mq
retail-~{ticket | lower}
https://~{branch | slug}.contoso.example
```

`lower`, `upper` and `slug` give the same result on every machine. `lower`, `upper`, `trim` and `unbase64` do not make a value safe for the text around it.

Several formats run from left to right, each on the result of the one before:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Host", "~{branch | slug}.contoso.example"),
        new("Secret", "~{password | trim | base64}"),
        new("Main", "Server=db;Password=~{encoded | unbase64 | conn}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o
        .AddFunc("branch", _ => "feature/ABC-50 New API")
        .AddFunc("password", _ => " ab;cd\n")
        .AddFunc("encoded", _ => "YWI7Y2Q="))
    .Build();

Console.WriteLine(configuration["Host"]);
// feature-abc-50-new-api.contoso.example
Console.WriteLine(configuration["Secret"]);
// YWI7Y2Q=
Console.WriteLine(configuration["Main"]);
// Server=db;Password="ab;cd"
```

- `slug` puts one `-` in place of all other characters in a row, also of `é`. Text next to the expression is not counted in the 63 characters. Two values can give the same slug.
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
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Wrong", "amqp://app:~{password}@mq"),
        new("Right", "amqp://app:~{password | url}@mq"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("password", _ => "p@ss/w#1"))
    .Build();

Console.WriteLine(new Uri(configuration["Wrong"]!).Host);
// ss
Console.WriteLine(new Uri(configuration["Right"]!).Host);
// mq
```

## Rules

- Formats run after the function and `??`. They also change a value from `??`: `~{env(DB_PWD) ?? a;b | conn}` gives `"a;b"`.
- Without a value, or after a failure, no format runs.
- One expression has at most 8 formats. Put `conn`, `json` or `url` last: `~{ticket | lower | conn}`.
- Use a format also for a user name or a branch, when it can have special characters: `User ID=~{user | conn}`.
- In a settings file, `json` is only for JSON inside a string. The file itself needs no format: the expression is replaced after the file is read.

## Limit of the format conn

**`conn` is right only when the expression is the whole value of a pair.** It puts quotes around a value with a special character or a space. In the middle of a value the quotes become a part of it:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Right", "Server=db;User ID=~{user | conn}"),
        new("Wrong", "Server=db;Database=orders-~{user | conn}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("user", _ => "Robin Poe"))
    .Build();

Console.WriteLine(configuration["Right"]);
// Server=db;User ID="Robin Poe"
Console.WriteLine(configuration["Wrong"]);
// Server=db;Database=orders-"Robin Poe"
```

For the second case write a function that gives the whole name, and use it as `Database=~{database | conn}`.

## Your own format

For everything else, your own format is one line of `AddFormat`:

```csharp
using System.Security;
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Xml", "<name>~{team | xml}</name>")])
    .AddExpressions(ExpressionMode.Expand, o => o
        .AddFunc("team", _ => "retail & food")
        .AddFormat("xml", value => SecurityElement.Escape(value)!))
    .Build();

Console.WriteLine(configuration["Xml"]);
// <name>retail &amp; food</name>
```

A name of a format follows the same rules as a name of a function. The built-in formats cannot be replaced.
