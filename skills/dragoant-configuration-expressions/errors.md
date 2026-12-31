# Errors

Every error ends with `Fix:` and `Docs:`. The last part of the `Docs:` link is a heading here. The same list for people: [Errors](https://dragoant.github.io/Configuration/errors/).

```text
Main: ~{stand} has no value. Source: MemoryConfigurationProvider. Fix: set the value where the function reads it, or add a fallback with ??. Docs: https://dragoant.github.io/Configuration/errors/#no-value
```

An error in a value starts with the key and names the source. A read shows the error of its key. `VerifyExpressions()` after `Build()` throws one exception with all errors, one line for each. With `AddConfigurationExpressions` the start of the host does this check, and the log has the same text in one entry with the level `Critical` and the id 6.

In code, do not parse the text:

- `ExpressionException.Code` is the heading here, such as `no-value`. With several mistakes it is the one of the first.
- `ExpressionException.Mistakes` has `Code`, `Key`, `Source` and `Message` of each mistake, and `Keys` has the keys.
- The entry of the log has the properties `Count`, `Code1`, `Key1`, `Source1`, `Docs1`, then `Code2` and so on.
- `bad-name`, `bad-timeout`, `section-name` and `preset-key` can be an `ArgumentException`, with the same id in `error.Data["Code"]`. `ExpressionException` has its id there too.

An error never shows a result, a quoted argument, a fallback, or the message of an exception from a function: it shows `***` or only the type. For a text that is wrong or unknown it shows only the position, counted from 0, because that text can be a part of a password. Open the file at the key to see it.

## In a value

### syntax

The text after `~{` is not a valid expression. **Fix:** correct it at the position. A name has only `a` to `z`, digits and single `-` between them: `~{Stand}` and `~{my_stand}` are wrong. One expression has at most 8 formats. Quote an argument that has `,` `(` `)` `{` `}` `'` `|` or `??`. When the text is not an expression, write `~{{`.

### unknown-function

No function has this name. **Fix:** add the extension or `o.AddFunc`, or correct the name. Inside `WithSchema("co", ...)` the name is `co:name`.

### unknown-format

No format has the name at this position. **Fix:** use one that the error lists, or add it with `o.AddFormat`. When the error says `is switched off`, the code has `o.UseTextFormats = false` or `o.UseEscapeFormats = false`: use another format or add your own with this name. Ask before you remove the switch.

### argument-count

The function takes another number of arguments. **Fix:** change them. An argument with a comma needs quotes: `~{file('a, b.txt')}`.

### no-value

The function ran and there is nothing: a missing variable, file or entry, or no branch. **Fix:** add the value where the function reads it, or write `??` with a fallback. A missing value inside an argument needs its own `??` there. For `~{keyring-user(name)}` the error has the command that stores the entry: give it to the user, because it asks for the password. For `~{branch}` and `~{ticket}` it names the key `ConfigurationExpressions:GitBranch` and the reason, such as a detached `HEAD`. For `~{preset}` it names the key that chooses the preset.

### key-not-set

`config` or `var` reads a key that no source has, often because of a typo. It is never a secret that is missing in a store. **Fix:** when the error says `Did you mean`, take that name for `var`. Else correct the name, or add the key that the error names: `~{var(Domain)}` needs `ConfigurationExpressions:Vars:Domain`. A name in quotes or from another expression is not shown. `??` replaces it.

### unused-variable

A variable in `ConfigurationExpressions:Vars` is set, but no expression in any source or preset uses it, and no code declares it. **Fix:** when the error says `Did you mean`, correct the name in the file after `Source:`. When code reads the variable, also with `ctx.ReadVariable`, declare it with `o.AddVar(name, description)`: the check sees such a read only when the function runs, and a plain value over the expression stops that. When nothing uses it, remove the line. Ask before you set `o.AllowUnusedVars = true`: it is for applications that share one `secrets.json`.

### unknown-setting

A key directly in the section `ConfigurationExpressions` has a name that the package does not know, such as `Var`. **Fix:** write `Vars`, `Presets`, `Preset` or `GitBranch`, or move the setting out of the section. `o.AllowUnusedVars` does not allow it.

### empty-variable-name

`~{var('')}` has no name, or the expression inside of `var` gave an empty text. `??` does not replace it. **Fix:** write the name of a key in the section `ConfigurationExpressions:Vars`.

### not-local

The environment is not in the local list, so expressions are not replaced. The usual reason on a developer machine: `ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT` is not set, and the application runs as `Production`. **Fix:** set it to `Development` in the launch profile. Without a host both must be local when both are set. When the code changes the sources or the environment of its host, for example with `Sources.Clear()`, add `o.EnvironmentName = builder.Environment.EnvironmentName;` to the call. In a real production environment, override the key with a plain value. Do not call `ExpandEverywhere()` without being asked, and never write a fixed name such as `"Development"` into `o.EnvironmentName`.

### cycle

Two keys read each other with `config(...)`. The error shows the path, `A -> B -> A`. **Fix:** give one of them a value that does not read the other.

### config-chain

Keys read each other in a row with `config(...)` or `var(...)`, and more than 32 expressions are inside of each other. The error shows the first key and the key where it stopped, and `??` does not replace it. **Fix:** write the value into a key that is nearer to the start, or let the keys read one common key.

### computed-key

`config(~{...})` reads a key that a function gave, and the value of that key is wrong. The key is not shown, because it can be a secret. **Fix:** read that key directly to see its own error.

## In a function

### function-failed

The function or its fallback threw an exception. Only the type is shown. **Fix:** debug the function. In your own function, use `ctx.Fail(problem, fix)` for a text that can be shown.

### function-stopped

An extension says what is wrong and how to correct it. **Fix:** do what the text after `Fix:` says. The errors of each store are in `stores.md`. When the fix is a command that prints a secret, ask the user to run it.

### store-unavailable

This machine cannot use the store at all: a tool such as `op`, `docker`, `kubectl` or `secret-tool` is not installed, the system has no keyring, no keyring service runs on Linux, there is no Vault token, or nobody is logged in to AWS or Azure. `??` does not replace it, unless the extension has `FallbackOnFailure = true`. **Fix:** do what the text after `Fix:` says, then restart the terminal and the IDE. A login is for the user. Your own function throws it with `ctx.Unavailable(problem, fix)`.

### no-login

The entry of `~{keyring-user(name)}` exists, but it has no login. `??` does not replace it, unless the extension has `FallbackOnFailure = true`. **Fix:** give the user the command in the error, and write the name of the entry for `NAME`. The user writes the login for `LOGIN`. It asks for the password, so the user runs it, not you. When the command first removes the old entry, tell the user to have the password ready.

### several-logins

On Linux several entries have the same service and different logins, or one of them has no login. **Fix:** the user removes the entries that are not used. Or write the login as plain text and read its password with `~{keyring(service, user)}`.

### format-failed

The format that the error names cannot use the value: `slug` found no ASCII letter or digit, `unbase64` got no correct base64 of a UTF-8 text, `base64` got half of a character, or a format of your own threw an exception. `??` does not help, because formats run after it. **Fix:** correct the value where the function reads it, or debug your own format.

### timeout

The function took longer than `FunctionTimeout`, 30 seconds by default, often because a store waits for the user. Then the other functions of the same extension are not called until the same time is over. **Fix:** unlock the store. When it is only slow, set `FunctionTimeout` on the extension or on the options. A value that comes after the time is not used. A function that asks a person can have `Timeout.InfiniteTimeSpan`.

### reads-itself

The function reads a configuration key that needs the same call again. A parallel call that takes too long gives this error too. **Fix:** do not read that key inside the function.

### command-not-found

`ctx.RunCommand` did not find the command. **Fix:** install it and add its folder to `PATH`, then restart the terminal and the IDE. A `.cmd` or `.bat` file is not started, and a relative folder in `PATH` is not searched.

### permissions-unknown

On Linux or macOS with a runtime older than .NET 7 nobody can tell who may execute a command, so it is not started. **Fix:** run the application on a supported version of .NET, or use the absolute path of the command in your own function.

### content-root

A relative path, the git repository or a started command needs the folder of the project, and it is not set, is not an absolute path or does not exist. **Fix:** when it is not set, call `AddExpressions` without an `ExpressionMode`: it finds the folder, with and without a host. When the folder is wrong, correct `o.ContentRoot` or the content root of the host, as an absolute path.

## In a preset

### presets-off

A source has `ConfigurationExpressions:Preset` or `ConfigurationExpressions:Presets`, but the code does not call `o.UsePresets()`, or `UsePresets(key)` takes the name from another key. A value with `~{preset}` but no `o.UsePresets()` has this error too. **Fix:** call `o.UsePresets()` where the application adds the expressions, or write the name into the key that the error names. Remove the key when nobody needs presets.

### unknown-preset

The key that chooses the preset, `ConfigurationExpressions:Preset` or the one in `UsePresets(key)`, has a name that is not in `ConfigurationExpressions:Presets`. The error lists the names, but does not show the wrong one. **Fix:** use one of them, or leave the value empty for no preset.

### several-presets

Only one preset can be chosen. The value that chooses has a comma, the key that chooses has keys below it, such as a list, or the name of a preset has a comma. **Fix:** write one name, and give each preset a name without a comma. Put the values that two presets need outside of the presets.

### preset-key

The value that chooses the preset reads the preset, or the preset changes it. **Fix:** write a plain name. When the call of `UsePresets` throws this, use a key that is not empty and not inside `ConfigurationExpressions:Presets`, or call it without a key.

### preset-list

A preset has a list that is shorter than the one below it, or an empty value over a section. .NET would keep the rest. **Fix:** write a list that is as long, or keep the list only in presets. Remove the empty value.

### preset-section

`ConfigurationExpressions:Presets`, or the name of a preset in it, has a text of its own. Often it is a typo for `ConfigurationExpressions:Preset`. An empty value is no mistake. **Fix:** write the name of the preset into the key that the error names, and remove the text. A value of a preset needs its own key below the name of the preset.

### preset-text

`config(...)` reads an expression inside `ConfigurationExpressions:Presets`, where it is only text. **Fix:** read the key without this section and the name.

## In the order of the sources

### later-source

A source that was added after the expressions has a value with an expression. Nobody replaces it. **Fix:** add the source before the call of `AddExpressions`, or call `AddExpressions(_ => { })` on the configuration builder after the source. In a test, use a plain value. A value of the chosen preset in such a source has this error too: write the key without `ConfigurationExpressions:Presets` and the name.

### later-override

`config(...)`, `var(...)` or `~{branch}` with `ConfigurationExpressions:GitBranch` reads a key, and a later source has another value for it. With `ConfigurationBuilder` and `Host.CreateDefaultBuilder` the expression cannot see that value. **Fix:** add the source before the call, or call `AddExpressions(_ => { })` on the configuration builder after the source.

### source-inserted

With `ConfigurationBuilder`, a source was inserted before the expressions after the call of `AddExpressions`. **Fix:** add it before the call, or call `AddExpressions(_ => { })` after it.

### must-be-last

The code has `o.MustBeLast = true`, and a source was added after the expressions, maybe with plain values only. The error names each one. **Fix:** move the call to the end, after the last source, or call `AddExpressions(_ => { })` on the configuration builder there. Do not remove the option without being asked. For a test that adds values last, see `testing.md`.

### expressions-missing

`VerifyExpressions()` was called on a configuration without expressions. An inner configuration, added with `AddConfiguration`, does not count. **Fix:** call `AddExpressions` on this configuration builder, after its last source.

### not-the-root

`VerifyExpressions()` was called on a section. **Fix:** call it on the result of `Build()`, in a web application on `app.Configuration`. For one section, call `FindExpressionMistakes("Contoso")` on the root.

## In the registration

These errors come from the call that adds the functions. That call then changes nothing.

### environment-not-certain

All names of the environment that the call found are local, but the host can have another one: its sources were removed or changed, it has no defaults, the call is in `ConfigureHostConfiguration`, or the builder has a base path from `SetBasePath`, the key `contentRoot` or variables with the prefix `DOTNET_` or `ASPNETCORE_`. **Fix:** move a call in `ConfigureHostConfiguration` to `ConfigureAppConfiguration`. Everywhere else add `o.EnvironmentName = builder.Environment.EnvironmentName;` to the call. With `Host.CreateDefaultBuilder` it is `context.HostingEnvironment.EnvironmentName`. Without a host, write `o.EnvironmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production";`. Never write a fixed `"Development"` there: then the functions run in production too.

### name-conflict

A name is already used. The error lists every conflict and who has each name. **Fix:** give your function another name, with `o.Rename("name", "new-name", x => ...)` for code that you cannot change, or put one registration inside `o.WithSchema("co", x => ...)`. A schema does not change a format, but `Rename` does. For a standard format such as `slug` the error names the switch of its group, `o.UseTextFormats = false` or `o.UseEscapeFormats = false`: prefer another name for your format. Keep one fallback for each function. When the same company method is called twice, delete one call. For a variable keep one `o.AddVar`: a schema and `Rename` do not change its name.

### reserved-name

`prefix`, `config`, `var`, `arg` and `preset` belong to the package. **Fix:** use another name.

### bad-name

A name of a function, a format or a schema has something else than the letters `a` to `z`, digits and single `-` between them. **Fix:** take the name that the error suggests, `short-name` for `short_name`, and change it in the values too. Do not write a schema into the name, use `WithSchema`. The name in `o.AddVar` is a configuration key, so `Db:Host` is allowed, but not an empty name or `Db::Host`.

### schema-in-schema

`WithSchema` is called inside another `WithSchema`. **Fix:** call it outside.

### rename

`Rename` does not find the old name among the functions and formats that are added inside of it. The error lists the names. **Fix:** use one of them. An extension adds its built-in functions only the first time it is added.

### fallback-unknown

A fallback has no function with its name. **Fix:** correct the name, and add the fallback inside the same `WithSchema` or `AddExtension` as the function.

### fallback-owner

The function comes from an extension and its fallback from the options, or the other way. **Fix:** add the fallback in the same place as the function. For an extension, that is the callback of `AddExtension`.

### fallback-arguments

A fallback and its function take a different number of arguments. **Fix:** give both the same number, or use `AddFallbackAny`.

### bad-timeout

`FunctionTimeout` is zero, negative or longer than 24 days and 20 hours. **Fix:** set a time like `TimeSpan.FromSeconds(30)`, or `Timeout.InfiniteTimeSpan` for a function that waits for a person.

### ticket-settings

`TicketPattern` of the Git extension has no group `ticket` or is not a regular expression, or `TicketProjects` has a text that is not the name of a project. **Fix:** write a pattern like `task_(?<ticket>[0-9]+)`, and a project like `ABC`, without `-`.

It comes from a value too: `~{ticket}` or `ctx.Ticket` needs `TicketProjects` for `TicketStyle.Key`, the default. `??` does not hide it. **Fix:** ask for the projects of the team and set `git.TicketProjects = ["ABC"]`. When the tickets are only numbers, set `git.TicketStyles = TicketStyle.Number`.

### section-name

Two extensions choose different names for the section of the package, or a `SectionName` is empty or has an empty part, such as `a::b`. **Fix:** set `o.SectionName` in the application, which wins over the extensions. Ask which name to take, because the settings files must have the same one.

### extension-not-added

Functions or formats are added to an extension object outside of its registration. **Fix:** add them in `AddBuiltIns` or in the callback of `AddExtension`.
