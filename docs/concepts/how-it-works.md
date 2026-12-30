# How it works

The library adds one more provider at the end of the configuration. It stores no values. When your code reads a key, it takes the text from the sources before it and replaces the expressions.

```mermaid
flowchart TD
    read["Your code reads a key"] --> later{"Does a source after<br/>the expressions have it?"}
    later -- yes --> laterValue["The later source answers"]
    later -- no --> has{"Does the text from the sources<br/>before have an expression?"}
    has -- no --> before["The source before answers,<br/>as without the library"]
    has -- yes --> mode{"Which mode?"}
    mode -- Verify --> error["Error"]
    mode -- Expand --> kept{"Is the result<br/>already there?"}
    kept -- yes --> answer["The text with the results"]
    kept -- no --> run["The function runs"] --> answer
```

The same in words:

1. A source that was added after the expressions wins. The library is not asked.
2. A value without an expression comes from its own source. The library does not touch it.
3. In [Verify mode](../environments.md#modes) an expression is an error.
4. In Expand mode the function runs, or its earlier result is used. The text with the results is the answer.

An escape, `~{{`, and a prefix directive are removed in both modes.

## What follows from this

- **An override works as always.** Only the text that counts is read, so a function for a value that is overridden never runs.
- **A changed file works.** The new text is replaced at the next read. There is no copy that can be old.
- **A mistake is never raw text.** An expression that cannot be replaced throws when its key is read.
- **Nothing runs by accident.** All names, formats and numbers of arguments in a value are checked before the first function of this value runs.

## How long a result stays

| Result | Stays |
| --- | --- |
| a value | until the application ends |
| no value | until the application ends |
| a failure or a timeout | for the [timeout](../functions.md#timeout), 30 seconds by default; then the next read tries again |
| a fallback in place of a failure | until the application ends |
| the value of `config(...)` | it is not kept, the key is read each time |

A result belongs to one configuration, to the name of the function and to its arguments. Two hosts in one test process share nothing. Many threads that read the same value at once start the function once.

## At the start of a host

All values are read once, before the hosted services are created. All mistakes come in one error. [With a host](../host.md#the-check-at-the-start) has the details.

## What was tested

| Part | Tested with |
| --- | --- |
| the engine | .NET 10 and .NET 11, with `ConfigurationBuilder`, `ConfigurationManager`, three host builders and `WebApplicationFactory` |
| the build for .NET Standard 2.0 | .NET 9, and .NET Framework 4.8 on Windows; a web host only by hand, on .NET 8; not with `WebApplicationFactory` |
| Git | real repositories: a normal checkout, worktrees, a submodule, a detached `HEAD`, a bare repository, the reftable format |
| 1Password | a program that answers like `op` |
| Keyring | Windows Credential Manager on Windows, Keychain on macOS, and GNOME Keyring in a container |
| Vault | a server of OpenBao in a container, and a small test server |
| Docker | a real container |
| Kubernetes | the real `kubectl` with a settings file of its own; no cluster |
| AWS | the container moto, and a small test server |
| Azure | the container Lowkey Vault, and a small test server |

**Not tested:**

- a real login with AWS SSO, with Azure and with 1Password,
- a server of HashiCorp Vault,
- KeePassXC as the keyring on Linux,
- a service account of 1Password, a managed identity of Azure and a role of an AWS machine,
- a newer AWS SDK than the 4.0 line.

The commands of other tools in these pages, for example to install them, were not run by the tests.

## Known limits

| Limit | Page |
| --- | --- |
| The format `conn` is right only when the expression is the whole value of a pair. | [Special characters](../formats.md#limit-of-the-format-conn) |
| On Windows, a keyring entry may be read wrongly when it is a text without ASCII characters, for example Chinese, Japanese or Hindi. | [Keyring](../keyring.md#limits) |
| A locked KeePassXC may look like a missing entry. | [Keyring](../keyring.md#limits) |
| `1pass` loses a line break at the end. | [1Password](../1password.md#limits) |
| A mount of version 1 in Vault looks like a missing secret. | [Vault](../vault.md#limits) |
| A deleted secret in Azure can look missing. | [Azure](../azure.md#limits) |
| Git names a worktree after the last folder of its path. | [Git](../git.md#worktree) |
| Two worktrees can get the same ports: the chance is 1 of 500. | [Git](../git.md#port) |
| A content root that is a link is followed as text. | [Environments and modes](../environments.md#content-root) |

One limit is about a failed start of a host: **a logger provider can hide the complete error.** When a logger provider reads a value with a mistake in its constructor, you can see only the error of this one key. Fix it and start again.
