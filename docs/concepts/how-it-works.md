# How it works

The library adds one more provider at the end of the configuration. It stores no values. When your code reads a key, it takes the text from the sources before it and replaces the expressions.

The sources lie on each other like layers, each one wins over those below it, and the expressions are the last layer under your code:

```mermaid
flowchart BT
    base["appsettings.json"] --> development["appsettings.Development.json"]
    development --> secrets["user secrets"]
    secrets --> variables["environment variables"]
    variables --> arguments["command line"]
    arguments --> expressions["the expressions"]
    stores["git, keyring, 1Password<br/>and other stores"] -. "asked only for an expression" .-> expressions
    expressions --> code["your code"]
```

This is the order of a standard host, such as `WebApplication.CreateBuilder`. It loads the user secrets only in `Development`.

What happens when your code reads one key:

```mermaid
flowchart TD
    read["Your code reads a key"] --> later{"Does a source after<br/>the expressions have it?"}
    later -- yes --> laterValue["The later source answers"]
    later -- no --> has{"Does the text from the sources<br/>before have an expression?"}
    has -- no --> before["The source before answers,<br/>as without the library"]
    has -- yes --> mode{"Which mode?"}
    mode -- Reject --> error["Error"]
    mode -- Expand --> kept{"Is the result<br/>already there?"}
    kept -- yes --> answer["The text with the results"]
    kept -- no --> run["The function runs"] --> answer
```

The same in words:

1. A source that was added after the expressions wins. The library is not asked.
2. A value without an expression comes from its own source. The library does not touch it.
3. In [Reject mode](../environments.md#modes) an expression is an error.
4. In Expand mode the function runs, or its earlier result is used. The text with the results is the answer.

An escape, `~{{`, and a prefix directive are removed in both modes.

## What follows from this

- **An override works as always.** Only the text that counts is read, so a function for a value that is overridden never runs.
- **A changed file works.** The new text is replaced at the next read. There is no copy that can be old.
- **A mistake is never raw text.** An expression that cannot be replaced throws when its key is read. Two reads give raw text, because the library does not replace there: a value from [a source that is added later](../builder.md#sources-that-come-later), and a key inside the section with the [presets](../presets.md).
- **Nothing runs by accident.** All names, formats and numbers of arguments in a value are checked before the first function of this value runs.

## How long a result stays

| Result | Stays |
| --- | --- |
| a value | as long as the configuration lives |
| no value | as long as the configuration lives |
| a failure or a timeout | for the [timeout](../functions.md#timeout), 30 seconds by default; then the next read tries again |
| a fallback in place of a failure | as long as the configuration lives |
| the value of `config(...)` | it is not kept, the key is read each time |

The configuration of an application lives until the application ends. A result belongs to one configuration, to the name of the function and to its arguments. Two hosts in one test process share nothing. Many threads that read the same value at once start the function once.

## At the start

`VerifyExpressions()` after `Build()` reads all values once. All mistakes come in one error. [Verify](../builder.md#verify) has the details. Without this call, each mistake is an error when its key is read.

[Reference](../reference.md#limits) has all limits, and [what was tested](../reference.md#what-was-tested).
