# Reference

All functions, formats and options in tables. A test compares them with the code. Each row links to the page that explains it.

## Functions

The constant has the name of the function, for example to add a [fallback in code](functions.md#fallbacks):

| Write | Value | Constant | Add | Page |
| --- | --- | --- | --- | --- |
| `~{var(Domain)}` | a variable from the section `ConfigurationExpressions:Vars` | none | nothing | [Variables](variables.md) |
| `~{config(Section:Key)}` | another key of the configuration | none | nothing | [Read another key](syntax.md#read-another-key) |
| `~{preset}` | the name of the chosen preset | none | `o.UsePresets()` | [The name in a value](presets.md#the-name-in-a-value) |
| `~{branch}` | the git branch | `GitExtension.Names.Branch` | `GitExtension` | [branch](git.md#branch) |
| `~{ticket}` | the id of the task in the branch | `GitExtension.Names.Ticket` | `GitExtension` | [Ticket](git.md#ticket) |
| `~{worktree}` | the name of the worktree | `GitExtension.Names.Worktree` | `GitExtension` | [worktree](git.md#worktree) |
| `~{port(5000)}` | a port for each worktree | `GitExtension.Names.Port` | `GitExtension` | [port](git.md#port) |
| `~{env(DB_PWD)}` | an environment variable | `EnvironmentExtension.Names.Env` | `EnvironmentExtension` | [env](environment.md#env) |
| `~{file(keys/db.txt)}` | the text of a file | `EnvironmentExtension.Names.File` | `EnvironmentExtension` | [file](environment.md#file) |
| `~{user}` | the user who runs the application | `EnvironmentExtension.Names.User` | `EnvironmentExtension` | [user](environment.md#user) |
| `~{machine}` | the name of the machine | `EnvironmentExtension.Names.Machine` | `EnvironmentExtension` | [machine](environment.md#machine) |
| `~{keyring(my-db)}` | a password from the keyring of the system | `KeyringExtension.Names.Keyring` | `KeyringExtension` | [Keyring](keyring.md) |
| `~{keyring-user(my-db)}` | the login of the same entry | `KeyringExtension.Names.KeyringUser` | `KeyringExtension` | [The login](keyring.md#the-login) |
| `~{1pass(op://dev/retail/password)}` | a field from 1Password | `OnePasswordExtension.Names.OnePass` | `OnePasswordExtension` | [1Password](1password.md) |
| `~{vault(app/db, password)}` | a field from Vault or OpenBao | `VaultExtension.Names.Vault` | `VaultExtension` | [Vault](vault.md) |
| `~{docker(contoso-db, 5432)}` | the host port of a container | `DockerExtension.Names.Docker` | `DockerExtension` | [Docker](docker.md) |
| `~{kube(namespace)}` | the namespace or the `context` of kubectl | `KubernetesExtension.Names.Kube` | `KubernetesExtension` | [Kubernetes](kubernetes.md) |
| `~{aws-secret(contoso/db, password)}` | a secret from AWS Secrets Manager, or a field of it | `AwsExtension.Names.Secret` | `AwsExtension` | [aws-secret](aws.md#aws-secret) |
| `~{aws-param(/contoso/api/key)}` | a parameter from AWS Parameter Store | `AwsExtension.Names.Param` | `AwsExtension` | [aws-param](aws.md#aws-param) |
| `~{azure-secret(contoso-dev, db-password)}` | a secret from Azure Key Vault | `AzureExtension.Names.Secret` | `AzureExtension` | [azure-secret](azure.md#azure-secret) |

`AwsExtension` and `AzureExtension` have their own [packages](README.md#packages).

## Formats

| Format | Use it for | Switch | Page |
| --- | --- | --- | --- |
| `conn` | the whole value of a pair in a connection string | `o.UseEscapeFormats` | [Limit of the format conn](formats.md#limit-of-the-format-conn) |
| `json` | JSON inside a value, between the quotes | `o.UseEscapeFormats` | [The formats](formats.md#the-formats) |
| `url` | one part of an address | `o.UseEscapeFormats` | [The formats](formats.md#the-formats) |
| `lower` | small letters | `o.UseTextFormats` | [The formats](formats.md#the-formats) |
| `upper` | capital letters | `o.UseTextFormats` | [The formats](formats.md#the-formats) |
| `slug` | a name in DNS or Kubernetes | `o.UseTextFormats` | [The formats](formats.md#the-formats) |
| `trim` | white space at the ends | `o.UseTextFormats` | [The formats](formats.md#the-formats) |
| `base64` | writes the value of a Kubernetes secret | `o.UseTextFormats` | [The formats](formats.md#the-formats) |
| `unbase64` | reads the value of a Kubernetes secret | `o.UseTextFormats` | [The formats](formats.md#the-formats) |

## Options

`o` is the parameter of the callback of [`AddExpressions`](builder.md), and of [`AddConfigurationExpressions`](host.md):

| Option | Default | What it does | Page |
| --- | --- | --- | --- |
| `o.LocalEnvironments` | `Development` | the environments where expressions are replaced | [Add a local environment](environments.md#add-a-local-environment) |
| `o.EnvironmentName` | `null` | the environment, when the call cannot find the one of the host | [Say the environment yourself](environments.md#say-the-environment-yourself) |
| `o.ContentRoot` | `null` | the folder for git, for relative paths and for commands; the call finds it, unless you pass an `ExpressionMode` | [Content root](environments.md#content-root) |
| `o.FunctionTimeout` | `30 seconds` | the time that a function has, and that a failure is kept | [Timeout](functions.md#timeout) |
| `o.LoggerFactory` | `null` | where the log goes; with `null` nothing is written, but with `AddConfigurationExpressions` it goes to the log of the host | [Set the log yourself](logging.md#set-the-log-yourself) |
| `o.UseTextFormats` | `true` | the formats for text | [Switch the standard formats off](formats.md#switch-the-standard-formats-off) |
| `o.UseEscapeFormats` | `true` | the formats that protect the text around a value | [Switch the standard formats off](formats.md#switch-the-standard-formats-off) |
| `o.MustBeLast` | `false` | makes every later source an error | [Must be last](builder.md#must-be-last) |
| `o.AllowUnusedVars` | `false` | allows a variable that no expression uses | [Check of the names](variables.md#check-of-the-names) |
| `o.SectionName` | `ConfigurationExpressions` | the section with everything that the package reads | [The section of the package](variables.md#the-section-of-the-package) |

## Settings of the extensions

The first four belong to every extension. `ShowsResults` and `SectionName` are not set but overridden, in your own extension:

| Setting | Default | What it does | Page |
| --- | --- | --- | --- |
| `ExpressionExtension.FunctionTimeout` | `null` | the timeout of its functions; with `null` that of `o` counts | [Timeout](functions.md#timeout) |
| `ExpressionExtension.FallbackOnFailure` | `false` | lets `??` also replace a failure | [Fallbacks](functions.md#fallbacks) |
| `ExpressionExtension.ShowsResults` | `false` | shows the results in the log; `true` in `GitExtension` | [Results](logging.md#results) |
| `ExpressionExtension.SectionName` | `null` | chooses the section of the package | [Choose the section](extensions.md#choose-the-section) |
| `GitExtension.TicketStyles` | `TicketStyle.Key` | how your team writes the id of a task | [Ticket](git.md#ticket) |
| `GitExtension.TicketProjects` | `empty` | the projects whose keys are tickets; `TicketStyle.Key` needs at least one | [Ticket](git.md#ticket) |
| `GitExtension.TicketPattern` | `null` | your own regular expression | [Ticket pattern](git.md#ticket-pattern) |
| `GitExtension.TicketFromCommit` | `false` | also reads the last commit | [Ticket from the last commit](git.md#ticket-from-the-last-commit) |
| `OnePasswordExtension.Account` | `null` | the account, when you have several | [1Password](1password.md#the-first-value) |
| `VaultExtension.Address` | `null` | the address of the server; with `null` the variable `VAULT_ADDR` counts | [Vault](vault.md#the-first-value) |
| `VaultExtension.Mount` | `secret` | the path of the key-value engine | [Vault](vault.md#the-first-value) |
| `VaultExtension.Namespace` | `null` | the namespace, for a server that has them | [Vault](vault.md#the-first-value) |
| `AwsExtension.Profile` | `null` | the profile of the AWS CLI | [Settings](aws.md#settings) |
| `AwsExtension.Region` | `null` | the region of the values | [Settings](aws.md#settings) |
| `AwsExtension.ServiceUrl` | `null` | the address of a test container | [Test container](aws.md#test-container) |
| `AzureExtension.Credential` | `null` | the login; with `null` the developer tools are asked | [Settings](azure.md#settings) |

## Calls

The calls on `o`. "In an extension" says if the callback of `AddExtension` has the same call:

| Call | What it does | In an extension | Page |
| --- | --- | --- | --- |
| `AddFunc` | adds a function with 0 to 3 arguments | yes | [Add a function](functions.md#add-a-function) |
| `AddFuncAny` | adds a function with any number of arguments | yes | [Add a function](functions.md#add-a-function) |
| `AddFallback` | adds a fallback in code | yes | [Fallbacks](functions.md#fallbacks) |
| `AddFallbackAny` | adds a fallback for any number of arguments | yes | [Fallbacks](functions.md#fallbacks) |
| `AddFormat` | adds a format | yes | [Your own format](formats.md#your-own-format) |
| `AddVar` | declares a variable | yes | [Declare a variable](variables.md#declare-a-variable) |
| `AddExtension` | adds an extension | no | [Your own extension](extensions.md) |
| `WithSchema` | puts a schema before the names of functions | no | [Schemas](functions.md#schemas) |
| `Rename` | changes one name | no | [Rename](functions.md#rename) |
| `UsePresets` | lays one preset over the other values | no | [Presets](presets.md) |
| `ExpandEverywhere` | replaces expressions in every environment | no | [Add a local environment](environments.md#add-a-local-environment) |

The calls on a built configuration are `VerifyExpressions()`, which [throws the mistakes](builder.md#verify), and `FindExpressionMistakes(section)`, which [returns them](builder.md#find-the-mistakes).

The members of the first parameter of a function are in [Context](functions.md#context), and those of a Git function in [Git](git.md#context). What a program can read from an error is in [Read an error](errors.md#read-an-error).

## Limits

| What | At most |
| --- | --- |
| formats in one expression | 8 |
| [expressions inside of each other](syntax.md#nesting) | 16 levels |
| [keys that read each other](syntax.md#read-another-key) with `config` or `var` | 32 expressions |
| [timeout](functions.md#timeout) | 24 days and 20 hours, or no limit with `Timeout.InfiniteTimeSpan` |
| output of a [command](functions.md#commands) | 16 MB |
| [file](environment.md#file) | 1 MB |
| answer of a [Vault server](vault.md#limits) | 4 MB |
| length of a [`slug`](formats.md#the-formats) | 63 characters |
| replaced expressions in the [log](logging.md#entries) | 10,000 |
| fallback warnings in the [log](logging.md#entries) | 1,000 |

### Known limits

| Limit | Page |
| --- | --- |
| The format `conn` is right only when the expression is the whole value of a pair. | [Formats](formats.md#limit-of-the-format-conn) |
| On Windows, a keyring entry may be read wrongly when it is a text without ASCII characters, for example Chinese, Japanese or Hindi. | [Keyring](keyring.md#limits) |
| A locked KeePassXC may look like a missing entry. | [Keyring](keyring.md#limits) |
| `1pass` loses a line break at the end. | [1Password](1password.md#limits) |
| A mount of version 1 in Vault looks like a missing secret. | [Vault](vault.md#limits) |
| A deleted secret in Azure can look missing. | [Azure](azure.md#limits) |
| Git names a worktree after the last folder of its path. | [Git](git.md#worktree) |
| Two worktrees can get the same ports: the chance is 1 of 500. | [Git](git.md#port) |
| Git does not find the real folder behind a `subst` drive, and on .NET Framework not behind a link. | [Git](git.md) |

One limit is about a failed start of a host: **a logger provider can hide the complete error.** When a logger provider reads a value with a mistake in its constructor, you can see only the error of this one key. Fix it and start again.

## What was tested

| Part | Tested with |
| --- | --- |
| the engine | .NET 10 and .NET 11, with `ConfigurationBuilder`, `ConfigurationManager`, three host builders and `WebApplicationFactory` |
| the build for .NET Standard 2.0 | .NET 9, also with `WebApplicationFactory`, and .NET Framework 4.8 on Windows; a web host on .NET 8 only by hand |
| Git | real repositories: a normal checkout, worktrees, a submodule, a detached `HEAD`, a bare repository, the reftable format |
| 1Password | a program that answers like `op` |
| Keyring | Windows Credential Manager on Windows, Keychain on macOS, and GNOME Keyring in a container |
| Vault | a server of OpenBao in a container, and a small test server |
| Docker | a real container |
| Kubernetes | the real `kubectl` with a settings file of its own; no cluster |
| AWS | the container moto, and a small test server |
| Azure | the container Lowkey Vault, and a small test server |

**Not tested:**

- a real login with `aws login`, with AWS SSO, with Azure and with 1Password,
- a server of HashiCorp Vault,
- KeePassXC as the keyring on Linux,
- a service account of 1Password, a managed identity of Azure and a role of an AWS machine,
- a newer AWS SDK than the 4.0 line,
- trimming, a single file and native AOT: the settings of an extension use reflection, so trimming can break them.

The commands of other tools in these pages, for example to install them, were not run by the tests.

## What can change

- Before 1.0.0 a minor version can change the API: the public types, the syntax, the names and the meaning of functions, formats, setting keys and options, their defaults, and the [id of an error](errors.md#read-an-error). The changelog says how to adapt.
- A minor version can also add functions, [formats](formats.md#new-formats) and options. When your application has its own function or format with the new name, the start fails with [`name-conflict`](errors.md#name-conflict), and the error says how to rename yours or to switch the new one off.
- The [port](git.md#port) of a worktree comes only from its name, so it is always the same.

The [changelog](https://github.com/DragoAnt/Configuration/blob/main/CHANGELOG.md) has every change.
