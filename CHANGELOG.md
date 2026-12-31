# Changelog

## 0.2.0 - 2026-12-31

This version is not stable yet. Before 1.0.0 a minor version can change the API, and the changelog says how to adapt.

A minor version can also add functions, formats and options. When your application has its own function or format with the new name, the start fails with `name-conflict`, and the error says how to rename yours or to switch the new one off.

**Breaking**, compared with 0.1.0-beta.2:

- A text on `ConfigurationExpressions:Presets`, or on the name of a preset in it, is the new error `preset-section` at the start. Before, it was ignored. Write the name of the preset into `ConfigurationExpressions:Preset`.
- `~{ticket}` and `ctx.Ticket` need `TicketProjects` for `TicketStyle.Key`, the default. Without it they are the error `ticket-settings`, which `??` does not hide. Before, `release/beta-1` had the ticket `beta-1`. Add `git.TicketProjects = ["ABC"]` with the projects of your team.
- `TicketStyle.Scope` finds a key such as `feat(ABC-50)` only when its project is in `TicketProjects`. Without projects only a number in the brackets counts, as in `fix(#123)`. Before, any 2 to 10 letters were a project, so `fix(utf-8)` had the ticket `utf-8`. When your team writes keys, add `git.TicketProjects = ["ABC"]`.
- Only the package can derive from `ExpressionExtension` directly, and the context of `ExpressionExtension<TContext>` must extend `ExpressionContext`. Derive your extension from `ExpressionExtension<TContext>`.
- Without a login for AWS, or with a profile that does not exist, `aws-secret` and `aws-param` have the id `store-unavailable`. Before, it was `function-stopped`, which stays for a login that is refused or expired, and when the package cannot check for a kept login with SSO, for example because a newer AWS SDK has moved a type. Correct a program that compares the id.
- `AddConfigurationExpressions(this IHostApplicationBuilder)` is replaced by the generic `AddConfigurationExpressions<TBuilder>(this TBuilder)`, which returns the type of its builder: a `WebApplicationBuilder` or a `HostApplicationBuilder` in place of the interface. These types hide some members of the interface, so `.Properties`, `.Configuration.Add(source)`, `.Configuration.Build()`, `.Configuration.Properties` and `.Configuration.GetReloadToken()` directly behind the call do not compile any more. Write `AddConfigurationExpressions<IHostApplicationBuilder>(o => ...)` there, or `.Configuration.Sources.Add(source)` for a source. `.Services`, `.Environment`, `.Logging`, `.Metrics` and calls such as `.Configuration.AddJsonFile(...)` compile as before. A library that was compiled with beta 2 must be compiled again.

New and fixed:

- `builder.Configuration.AddExpressions(o => o.AddExtension<GitExtension>())` is now the main call of an application, in the same place as `AddUserSecrets`. It finds the environment and the content root by itself: it replaces expressions in a local environment, and in every other one an expression is an error when its key is read. Call `app.Configuration.VerifyExpressions()` after `Build()` to find all mistakes before the start.
    - The environment is the one that the host has read. The key `environment` in `appsettings.json` and a variable `ENVIRONMENT` do not change it. Without a host the key `environment` of a source in memory, of the command line or of variables with a prefix counts together with `DOTNET_ENVIRONMENT` and `ASPNETCORE_ENVIRONMENT`: each that is set must be local. When nothing is set it is `Production`.
    - `o.EnvironmentName = builder.Environment.EnvironmentName` tells the environment, for a program that changes the sources or the environment of its host. When the call cannot be certain, for example after `Sources.Clear()`, on an empty host, in `ConfigureHostConfiguration` or with `SetBasePath`, nothing is replaced: one name that is not local is enough for `not-local`, and only local names are the new error `environment-not-certain` at the call.
    - The content root is the one of the host. Without a host it is the base path of the configuration builder, or the current folder.
    - Before, this call without an earlier one was the error `expressions-missing`. After an earlier call it still adds to it. Then it looks for the environment again, and the stricter one of the two calls wins; a mode that the earlier call has passed stays.
    - `AddConfigurationExpressions` stays, and adds the check at the start and the log of the host. Both calls work together in any order: there is one check, and the stricter environment wins. An earlier `AddExpressions(ExpressionMode.Reject, ...)` stays strict too.
- `WebApplication.CreateBuilder(args).AddConfigurationExpressions(o => ...).Build()` compiles, and so does the same chain with `Host.CreateApplicationBuilder(args)`.
- The error for a variable that is not set names a similar one: `Did you mean Domain?`. This works for `~{var(Domian)}`. Thanks to [@SuNeK9](https://github.com/SuNeK9), who sent the same fix in [#10](https://github.com/DragoAnt/Configuration/pull/10).
- `ExpressionException` has its id also in `Data["Code"]`, like the exceptions of .NET that the package throws.
- The error `name-conflict` first says how to give your function another name, and then how to use a schema.
- `aws-secret` and `aws-param` work with `aws login` of the AWS CLI 2.32 and newer, which needs no IAM Identity Center. Without a session the error is `store-unavailable`, and its fix names `aws login` and `aws sso login`. For a profile with `role_arn` the fix names its source profile, which has the login. The Aws package has the new dependency `AWSSDK.Signin`, which brings `BouncyCastle.Cryptography` to an application on .NET Framework.
- `TicketFromCommit` reads the commit of your project also when the application starts in a git hook. Before, the variable `GIT_DIR` of the hook could give the ticket of another repository. The git settings `log.showSignature` and `i18n.logOutputEncoding` do not change the result any more.
- `TicketFromCommit` is an error when git refuses to read the repository, for example because it belongs to another user. Before, there was no value, so `??` hid it.
- `GitExtension` follows a symbolic link or a junction in the path of the project, as git does. Before, a link to a folder of a repository gave no value, or the branch of the repository around the link. .NET Framework does not follow links.
- `AddExpressions` works also when the current folder was deleted, as can happen on Linux. Before, the call failed, also with `o.ContentRoot`. Now only a value that needs the folder is an error.
- The fix of the error `not-local` names `ASPNETCORE_ENVIRONMENT` too. Before, it named only `DOTNET_ENVIRONMENT`, also when that one was right.
- `~{user}` has no value for a user id without a name, as in a container that runs with any id. Before, it was an empty text, so `retail-~{user}` was the same for everybody. Use `~{user ?? app}` there.
- On Linux, `keyring-user` gives a login with letters such as `ë` also in a session without a language. Before, it gave `*` in place of each one.
- A command in a content root with a path longer than 258 characters has its own error text on Windows.
- `check-secrets.cs` ends with 3 when a value can be a secret. Before, it was 1, which is also the exit code of a build that fails. Correct a script that compares the exit code.
- `check-secrets.cs` finds a plain value under a key with the word `Pw` or `Pin`, and under a key with letters that are not ASCII, such as `пароль`, because its words are English.
- `check-secrets.cs` finds `CONNECTION STRING` in a comment also on a computer with the Turkish language.
- New [samples](https://dragoant.github.io/Configuration/samples/): a web application, a console application, tests and a container. `Console` and `Web` can be copied alone.
- `check-secrets.cs` of the skill writes UTF-8, so a path or a key with letters such as `做好事` is shown and not `???`.
- CI installs the packed engine into the samples, and all three packed packages into a test project for each framework. A release runs this test project before the push.

## 0.1.0-beta.2 - 2026-12-31

### DragoAnt.Configuration.Expressions

**Breaking:**

- A name of a function, a format or a schema has only the letters `a` to `z`, digits and single `-` between them. Capital letters and `_` were allowed in beta 1. Now they are an error that suggests a correct name, such as `short-name` for `short_name`. Change the name in the code and in the values.
- A chain of `config(...)` can have 32 expressions inside of each other. Before, the limit was 100 keys, and deeply nested expressions could end the application with a stack overflow.
- The variable `DA_EXPRESSIONS_GIT_BRANCH` is not read any more: rename it to `ConfigurationExpressions__GitBranch`. The branch for a container or for CI is now the key `ConfigurationExpressions:GitBranch`. Without a host, add the environment variables as a source before the expressions.
- A section with the name Presets at the root of the configuration is now checked like any other: its functions run at the start, and an expression in it is an error in an environment that is not local. Beta 1 left it out. Leave the section where it is, and write `~{{` for `~{` where the text is not an expression.
- The Git extension has the new function `ticket`. Your own function `ticket` next to `GitExtension` is a name conflict: rename or remove it.
- There are six new standard formats: `lower`, `upper`, `slug`, `trim`, `base64` and `unbase64`. Your own format with one of these names is a name conflict: rename it, or set `o.UseTextFormats = false`.
- An environment variable that nothing in the application names, such as a commit message in CI with the text `~{...}`, is never replaced. Every read gives its text, no function runs and there is no error. To have it replaced, give its name a section (`Db__Main`) or a prefix, put the key into `appsettings.json` too, or read it with `config(...)`. An entry in the log with the level `Information` names such a variable.
- New names in the code:

    | Beta 1 | Now |
    | --- | --- |
    | `ExpressionMode.Verify` | `ExpressionMode.Reject`; `VerifyExpressions()` keeps its name |
    | `CommandTimeout`, on the options and on an extension | `FunctionTimeout` |
    | `AddBuiltInFunctions` | `AddBuiltIns` |

- `GitContext` extends `ExpressionContext`, so `ctx.Expression.RunCommand(...)` is now `ctx.RunCommand(...)`. `ctx.Branch` is `null` without a branch; before, it ended the function with no value. The compiler does not warn: on a detached `HEAD`, `$"feature-{ctx.Branch}"` is now `feature-`, and `??` does not replace it. Check every use of `ctx.Branch`: write `ctx.Branch ?? throw ctx.NoValue()` to keep the old behavior. `ctx.Worktree` is new and is also `null` when there is none.
- The constructor of `ExpressionOptions` is internal. You get the options in the callback of `AddExpressions` or `AddConfigurationExpressions`.
- The last part of the link in some errors has a new name: `failed-by-author` is `function-stopped`, `command-timeout` is `bad-timeout`, and `source-added-later` is `source-inserted`.
- `config` with a key that nobody sets has the new id `key-not-set`. It was `no-value`, which now only means that a function or a store has nothing.
- A store that this machine cannot use has the new id `store-unavailable`: `op`, `secret-tool`, `docker` or `kubectl` is not installed, the system has no keyring, no keyring service runs on Linux, or there is no Vault token. Before, it was `failed-by-author` or `command-not-found`. A locked store is `function-stopped`.
- A value that a function returns after its timeout is not used. The call is the error `timeout`, and a fallback counts as after every timeout. In beta 1 the late value was used.

New and fixed:

- The packages ask for `Microsoft.Extensions.*` 10.0.0 or later, and 11.0.0 or later on .NET 11, so an application with an older patch can use them.
- An extension can bring formats with `AddFormat`, and `Rename` also changes a format.
- `o.UseTextFormats = false` removes the standard formats `lower`, `upper`, `slug`, `trim`, `base64` and `unbase64`, and `o.UseEscapeFormats = false` removes `conn`, `json` and `url`. So your own format can have one of these names.
- `o.MustBeLast = true` makes every source that is added after the expressions an error, also one with plain values.
- The page [Formats](https://dragoant.github.io/Configuration/formats/) has a table of all standard formats with their limits.
- The doc comment of every public member says what happens in the special cases, and links to its section of the documentation.
- The page [Local settings in secrets.json](https://dragoant.github.io/Configuration/secrets-json/): how the user secrets file holds the settings of one machine without a plain secret, so that an agent may read and edit it.
- The skill has `check-secrets.cs`. It says which keys of a `secrets.json` can have a plain secret, and never shows a value. The skill tells an agent to run it first and to put local settings into this file.
- `~{keyring-user(my-db)}` gives the login of a keyring entry, so a connection string needs neither the login nor the password as plain text. An entry that does not exist has no value, the same as with `keyring`, so `??` works. An entry without a login is the error `no-login`.
- `ctx.Unavailable(problem, fix)` ends your own function with the id `store-unavailable`.
- `FunctionTimeout` can be `Timeout.InfiniteTimeSpan`, for a function that waits for a person. A second thread that reads the same expression waits and gets the same result.
- `FindExpressionMistakes()` is the check of `VerifyExpressions()`, but it returns the mistakes. `FindExpressionMistakes("Contoso")` checks only one section, and the functions of other sections do not run.
- A function can read a variable with `ctx.ReadVariable` on another thread.
- Two recipes: [several environments in one process](https://dragoant.github.io/Configuration/builder/#several-environments-in-one-process) and [ask for a missing login](https://dragoant.github.io/Configuration/functions/#ask-for-a-missing-login).
- A timeout while the Vault server sends its answer is always shown as a timeout.
- A command that writes more than 16 MB is always the same error, also when its exit code is not 0.
- Arguments that are too long for the system have their own error text.
- The error for a content root that is not an absolute path links to its section.
- The error for a later value of a computed key names an expression that is in the value of the shown key.
- Everything that the package reads for itself is in one section, `ConfigurationExpressions`. `o.SectionName` gives it another name, and an extension can choose the name for its applications.
- `~{var(Domain)}` reads the key `ConfigurationExpressions:Vars:Domain`, so a value is written once and used in many settings.
- `~{ticket}` in the Git extension gives the id of the task in the branch, and the formats `lower` and `upper` change its letters. `TicketStyles`, `TicketProjects` and `TicketPattern` say how your team writes an id.
- An expression can have up to 8 formats, such as `~{ticket | lower | conn}`.
- `UsePresets()` lays one named section of `ConfigurationExpressions:Presets` over the other values, and `~{preset}` gives its name. The key `ConfigurationExpressions:Preset` chooses it, or another key with `UsePresets(key)`. One of these keys, or `~{preset}` in a value, without `UsePresets()` is the error `presets-off` at the start. Only one preset can be chosen: a comma in the choice or in the name of a preset, and a list under the key, are the error `several-presets`.
- A variable that no expression uses, and an unknown key in the section `ConfigurationExpressions`, are errors at the start. The error shows the source, the nearest name and all known names. `o.AllowUnusedVars = true` allows unused variables.
- `o.AddVar(name, description, defaultValue)` declares a variable that code reads, also in an extension.
- `ctx.ReadVariable(name)` reads a variable inside a function, with its expressions replaced. Declare every variable that a function reads with `o.AddVar`: the check at the start sees the read only when the function runs, and it does not run when a plain value is over its expression.
- `AddExpressions(_ => { })`, without a mode, adds to an earlier call and keeps its mode, its environment and its settings. Use it after a source that comes later, for example in a test.
- `ExpressionException.Code` has a stable id, which is the last part of the link in the error, and `Mistakes` lists every mistake as an `ExpressionMistake` with its id, key, source and text.
- An error of `keyring` or `keyring-user` never shows a quoted or computed argument, and the log hides the result of a function that reads a setting with an expression.
- A key with thousands of parts does not end the application with a stack overflow.
- A second call that throws also restores the settings of the extensions.
- A failed start of the host writes one entry with the level `Critical` to the log, with the id, the key, the source and the link of each mistake.
- An error is always one line for each mistake, and more fixes name the exact line to write.

### DragoAnt.Configuration.Expressions.Azure

**Breaking:**

- Without any login, `azure-secret` has the new id `store-unavailable`. Before, it was `failed-by-author`. A login that is refused is `function-stopped`.

## 0.1.0-beta.1 - 2026-12-30

The first beta. The packages have builds for .NET Standard 2.0, .NET 10 and .NET 11, so they also work on .NET 8, .NET 9 and .NET Framework 4.8.

### DragoAnt.Configuration.Expressions

- Expressions such as `~{branch}` or `~{env(DB_PWD) ?? dev}` in configuration values, replaced when a value is read.
- `AddConfigurationExpressions` for a host and `AddExpressions` for a configuration builder.
- Two modes: expressions are replaced in local environments and are an error in all others.
- A check at the start of the host that shows all wrong keys in one error. `VerifyExpressions()` does the same without a host.
- Own functions with `AddFunc`, fallbacks with `AddFallback`, and formats with `AddFormat`.
- `WithSchema` and `Rename` for two functions with the same name.
- The formats `conn`, `json` and `url` for special characters.
- The extensions Environment, Git, 1Password, Keyring, Vault, Docker and Kubernetes.

### DragoAnt.Configuration.Expressions.Aws

- `aws-secret` reads AWS Secrets Manager, and `aws-param` reads Parameter Store.

### DragoAnt.Configuration.Expressions.Azure

- `azure-secret` reads Azure Key Vault.
