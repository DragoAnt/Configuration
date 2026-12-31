# Errors

## Read an error

Every error says what is wrong, how to fix it, and has a link to its section on this page:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("stand", _ => null)); // must be last: values added below are not replaced

try
{
    _ = builder.Configuration["Database"];
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Message);
    // Database: ~{stand} has no value. Source: MemoryConfigurationProvider. Fix: set the value where the function reads it, or add a fallback with ??. Docs: https://dragoant.github.io/Configuration/errors/#no-value
    Console.WriteLine(error.Code);
    // no-value
}
```

- The error starts with the key. **Source** is the configuration source that has the text. The text after **Fix** can be done as it is written.
- A read, as here, shows the mistake of its key. With [`VerifyExpressions()`](builder.md#verify) after `Build()`, one exception has all mistakes, one in each line. With [`AddConfigurationExpressions`](host.md) the start of the host does this check, and the [log](logging.md#a-failed-start) has the same text in one entry with the level `Critical`.
- An environment variable that nothing in the application names is plain text, so it never has an error. See [Environment variables that are not yours](containers.md#environment-variables-that-are-not-yours).
- An error cannot be switched off. Only for [unused variables](#unused-variable) there is a switch.
- To get the mistakes as a list and not as an exception, or only those of one section, call [`FindExpressionMistakes`](builder.md#find-the-mistakes).

**For a program or an agent**, the type `ExpressionException` has the same without the text around it:

| Member | What it has |
| --- | --- |
| `Code` | the id of the mistake, which is also the last part of the link, such as `no-value`. It stays the same when the text changes. With several mistakes it is the id of the first one. |
| `Mistakes` | every mistake with `Code`, `Key`, `Source` and `Message`. `Key` is null when the mistake is in a call and not in a value, and `Source` is null when the mistake has none. |
| `Keys` | the keys with a mistake. It is empty when the registration is wrong. |

These ids say what a program can do when a secret does not come:

| Id | What it means | What a program can do |
| --- | --- | --- |
| [`key-not-set`](#key-not-set) | `config` or `var` names a key that nobody sets, often a typo | stop: the settings are wrong |
| [`no-value`](#no-value) | the store works and has nothing with this name | ask for the value, or skip a live test |
| [`store-unavailable`](#store-unavailable) | this machine cannot use the store: no tool, no keyring or no login | ask for the login, or skip a live test |
| [`function-stopped`](#function-stopped) | the store is there, but it is locked or refused | show the text after `Fix:` |

A few mistakes in the arguments of a call are an `ArgumentException` of .NET: [Bad name](#bad-name), [Bad timeout](#bad-timeout), [Section name](#section-name) and [Preset key](#preset-key). They have the id in `error.Data["Code"]`, and `ExpressionException` has it there too, so a program can read it in one place.

**What an error hides.** A quoted argument and a fallback are shown as `***`. For a wrong text or an unknown name you see only the position, because the text can be a part of a real password. The position counts from 0. A result and the message of another exception are never shown.

## Name conflict

`These names are already used: 'stand' is used by Git and AddFunc in Contoso.Orders.`

Two functions, two formats or two fallbacks have the same name. The error lists all conflicts of the call and who uses each name. Nothing of the call was added.

**Fix:** give your function another name. For code that you cannot change, use `o.Rename("stand", "co-stand", x => x.AddContoso())`. This also works for a format.

**Or:** put one registration into `o.WithSchema("co", x => x.AddContoso())`. Its functions are then `~{co:stand}`. A schema does not change a format. Keep one fallback for each function. See [Schemas](functions.md#schemas).

**For a standard format,** such as `slug`, the error says `'slug' is used by TextFormats`. Give your format another name, or remove the group with the switch in the error: `o.UseTextFormats = false` or `o.UseEscapeFormats = false`. See [Switch the standard formats off](formats.md#switch-the-standard-formats-off).

**For a variable,** keep one `o.AddVar`. A schema and `Rename` do not change the name of a variable. See [Declare a variable](variables.md#declare-a-variable).

## Fallback unknown

A fallback in code has a name that no function has.

**Fix:** correct the name.

**Or:** add the fallback inside the same `WithSchema` or `AddExtension` as its function. See [Fallbacks](functions.md#fallbacks).

## Fallback owner

The function comes from one place and its fallback from another. For example, the function is from an extension and the fallback is from `o.AddFallback`.

**Fix:** add the fallback for a function of an extension in the callback of `AddExtension`.

**Or:** for a function that was added with `o.AddFunc`, use `o.AddFallback`.

## Fallback arguments

The fallback takes another number of arguments than its function.

**Fix:** give both the same number of arguments.

**Or:** use `AddFallbackAny`, which gets all arguments as a list.

## Reserved name

A function or a fallback has the name `prefix`, `config`, `var`, `arg` or `preset`.

**Fix:** use another name.

**Or:** there is no other way. Inside a schema the name is reserved too.

## Bad name

`'short_name' is not a valid name. A name has only the letters a-z, digits and single '-' between them. Fix: use 'short-name'.`

A name of a function, a format or a schema breaks this rule, for example with a capital letter, a `_`, or a `-` at an end. The type of this exception is `ArgumentException`.

**Fix:** use the name that the error suggests, and write it in the values too.

**Or:** for a name with `:`, use [`WithSchema`](functions.md#schemas).

The name of a variable in `o.AddVar` is a configuration key, so `Db:Host` and `DB_NAME` are allowed there. It is wrong only when it is empty or has an empty part, such as `Db::Host`.

## Bad timeout

`FunctionTimeout` is zero, less than zero, or more than 24 days and 20 hours. The type of this exception is `ArgumentOutOfRangeException`.

**Fix:** set a time such as `TimeSpan.FromSeconds(30)`. For a function that waits for a person, set `Timeout.InfiniteTimeSpan`, which has no limit.

**Or:** on an extension, set `null` to use the time of the options.

## Ticket settings

`TicketPattern` of the Git extension is not a regular expression with a group `ticket`, or a text in `TicketProjects` is not the name of a project.

**Fix:** put the id into the group, such as `task_(?<ticket>[0-9]+)`. For a project, write only the part before the `-`, such as `ABC`.

**Or:** leave the pattern out and use [`TicketStyles`](git.md#ticket).

A second text is `TicketProjects of the git extension is empty`: `~{ticket}` or `ctx.Ticket` looks for a key such as `ABC-50`, and nobody said which projects your team has. The branch `release/beta-1` would then have the ticket `beta-1`. `??` does not hide this error. Add `git.TicketProjects = ["ABC"]` in the callback of `AddExtension<GitExtension>`, or set `TicketStyles` without `TicketStyle.Key`.

## Section name

`The extensions choose different sections for the package: 'ContosoExpressions' by Contoso, 'RetailExpressions' by Retail.`

Two extensions choose different names for the [section of the package](variables.md#the-section-of-the-package). Nothing of the call was added.

**Fix:** set `o.SectionName` in the application. It wins over the extensions.

**Or:** when the error says that a name is empty or has an empty part, write a name such as `ContosoExpressions` or `Contoso:Expressions`. The type of this exception is `ArgumentException`.

## Schema in schema

`WithSchema` is called inside another `WithSchema`.

**Fix:** call it outside of the other one. A name has one schema.

**Or:** use [`Rename`](functions.md#rename) inside the schema, when two names in it are the same.

## Rename

`Rename` cannot find the old name among the functions and formats that are added inside it. The error lists the names that are there.

**Fix:** use one of these names.

**Or:** when the list has no names of an extension, look for an earlier `AddExtension` of the same type. An extension adds its built-in functions only the first time. Put `Rename` around that call.

## Extension not added

Code adds a function or a format to an extension that is not open. For example, it calls `new ContosoExtension().AddFunc(...)`, or it keeps the extension from a callback and uses it later.

**Fix:** add functions in the callback of `AddExtension`.

**Or:** add them in `AddBuiltIns` of your own extension.

## Source inserted

With `ConfigurationBuilder`, a source was inserted before the expressions after the call of `AddExpressions`. The error comes from `Build`.

**Fix:** add the source before the call.

**Or:** call `AddExpressions(_ => { })` on the configuration builder after you insert it. See [Sources that come later](builder.md#sources-that-come-later).

## Must be last

`These sources were added after the expressions: JsonConfigurationProvider for 'contoso.json' (Optional). With MustBeLast this is an error.`

The code has `o.MustBeLast = true`, and a source was added after the call. This is an error also when the source has only plain values. The error comes from `Build`, from `VerifyExpressions()`, from the start of a host with `AddConfigurationExpressions`, or from a read of a value. See [Must be last](builder.md#must-be-last).

**Fix:** move the call to the end, after the last source.

**Or:** call `AddExpressions(_ => { })` on the configuration builder after the source. It keeps the mode and the settings of the first call. When a test adds the source on purpose, see [Testing](testing.md#an-application-with-mustbelast).

## Expressions missing

`VerifyExpressions()` was called on a configuration that has no expressions. This is also so when only an inner configuration, added with `AddConfiguration`, has them.

**Fix:** call `AddExpressions` on this configuration builder, after its last source.

**Or:** call `AddConfigurationExpressions` on the host builder.

## Not the root

`VerifyExpressions()` was called on a section.

**Fix:** call it on the result of `Build()`, in a web application on `app.Configuration`.

**Or:** to check only one section, call [`FindExpressionMistakes`](builder.md#find-the-mistakes) on the root with the name of the section.

## Later source

A value with an expression, an escape or a prefix directive is in a source that was added after the expressions. Nobody replaces it.

**Fix:** add the source before the call of `AddExpressions`.

**Or:** call `AddExpressions(_ => { })` on the configuration builder after the source, or write a plain value there. In a test, use plain values: see [Testing](testing.md).

The same error comes for a value of the chosen [preset](presets.md) in such a source. There, write the key without `ConfigurationExpressions:Presets` and the name.

## Later override

An expression reads a key with `config(...)` or `var(...)`, or `~{branch}` reads `ConfigurationExpressions:GitBranch`, and a source that was added after the expressions also has a value for this key. The expression would not see that value. This happens with `ConfigurationBuilder` and with `Host.CreateDefaultBuilder`.

**Fix:** add the source before the call of `AddExpressions`.

**Or:** call `AddExpressions(_ => { })` on the configuration builder after the source.

The key that chooses the [preset](presets.md) has the same error.

## Presets off

`ConfigurationExpressions:Preset: the presets are off, so this key has no effect.`

A settings file has `ConfigurationExpressions:Preset` or `ConfigurationExpressions:Presets`, but the code does not call `o.UsePresets()`. So nobody reads the key. A value with `~{preset}` has the same id, with the text `the expression at position 0 reads the name of the preset, but the presets are off`.

**Fix:** call [`o.UsePresets()`](presets.md) where the application adds the expressions.

**Or:** remove the key or the expression.

A second text is `the key Contoso:Stage chooses the preset, so this key has no effect`: the code calls `o.UsePresets("Contoso:Stage")`. Write the name of the preset into that key and remove this one, or call `o.UsePresets()` without a key.

## Unknown preset

`ConfigurationExpressions:Preset: no preset has the name in this value. Did you mean stage? Presets: feature, stage.`

The key that chooses the preset has a name that is not in the section `ConfigurationExpressions:Presets`. Every read is then an error. The wrong name is not shown, because an error never shows a value.

**Fix:** use one of the names in the error. An empty value chooses no preset.

**Or:** add the preset to a source that is added before the expressions.

## Several presets

`ConfigurationExpressions:Preset: this value has a comma, but only one preset can be chosen.`

One configuration has one preset. Three texts look like more than one, and each is an error:

- the value that chooses has a comma, such as `stage,feature`. The value is not shown.
- the key that chooses has keys below it, such as a list. This counts for a source before and after the expressions.
- the name of a preset has a comma. The check finds it also when nobody chooses this preset.

**Fix:** write the name of one preset, or give the preset a name without a comma.

**Or:** put the values that both presets need into the settings outside of the presets.

## Preset key

The value that chooses the preset reads the preset: with `~{preset}`, or with `config(...)` and a key that the preset changes. The error comes too when the preset has a value for the key that chooses.

**Fix:** write the plain name of a preset, or read only keys that are not in the preset.

**Or:** when the error comes from the call of `UsePresets`, use a key that is not empty and not inside `ConfigurationExpressions:Presets`, or no key at all. The type of this exception is `ArgumentException`.

## Preset list

A preset has a list that is shorter than the list below it, or an empty value (`null`, `""`, `[]` or `{}`) for a key with other keys below it. .NET would keep the rest: `[x]` over `[a, b, c]` gives `x, b, c`.

**Fix:** write a list that is as long. For a section, remove the key from the preset or write the values that change.

**Or:** keep the list only in presets, one for each.

## Preset section

`ConfigurationExpressions:Presets: only the keys below this one count, so its own text has no effect.`

The section with the presets, or the name of a preset in it, has a text of its own. Often the key that chooses the preset has a typo: `ConfigurationExpressions:Presets` with an `s`. No preset would then be chosen. An empty value is no mistake.

**Fix:** write the name into the key that chooses, `ConfigurationExpressions:Preset`, and remove the text.

**Or:** for a value of a preset, write its key below the name: `ConfigurationExpressions:Presets:stage:Orders`.

## Preset text

`config(...)` reads a key inside `ConfigurationExpressions:Presets`, and its value has an expression. There it is only text.

**Fix:** read the key without `ConfigurationExpressions:Presets` and the name. It has the value of the chosen preset.

**Or:** move the common value to a key outside of the presets, and read it from both.

## Computed key

`config(...)` or `var(...)` got its key from another expression, and the value of that key is wrong. The key is not shown, because it can be a secret.

**Fix:** read that key directly to see its own error.

**Or:** look for a cycle: the value of that key can read the first one again.

## Function stopped

`ConnectionStrings:Main: ~{1pass(op://dev/retail/password)} failed: 1Password did not give the value.`

The function stopped with a text of its author. All built-in extensions use this, for example for a store that is locked or a request that is refused. A store that this machine cannot use at all is [Store unavailable](#store-unavailable).

**Fix:** do what the error says after `Fix:`.

**Or:** read the page of the extension: [Environment](environment.md), [Git](git.md), [1Password](1password.md), [Keyring](keyring.md), [Vault](vault.md), [Docker](docker.md), [Kubernetes](kubernetes.md), [AWS](aws.md), [Azure](azure.md). To go on without the store, use a [fallback](functions.md#fallbacks).

The error is kept for the [timeout](functions.md#timeout), 30 seconds by default. Then the next read tries again.

## Store unavailable

`Main: ~{1pass(op://dev/retail/password)} failed: the command 'op' is not found.`

This machine cannot use the store at all. The built-in extensions have this error in these cases:

| Extension | Case |
| --- | --- |
| [Keyring](keyring.md) | the system has no keyring, `secret-tool` is not installed or no keyring service runs, as on a server (Linux), or the logon session has no Windows credentials, as over a network logon |
| [1Password](1password.md), [Docker](docker.md), [Kubernetes](kubernetes.md) | `op`, `docker` or `kubectl` is not installed or not in `PATH` |
| [Vault](vault.md) | there is no token: `VAULT_TOKEN` is not set, and nobody ran `vault login` |
| [AWS](aws.md) | nobody is logged in, or the profile does not exist on this machine |
| [Azure](azure.md) | nobody is logged in |

`??` replaces this error only with `FallbackOnFailure`. A [fallback in code](functions.md#fallbacks) replaces it always.

**Fix:** do what the error says after `Fix:`. After you install a tool, restart the terminal and the IDE.

**Or:** in a program, look at `Code` and [ask for the login](functions.md#ask-for-a-missing-login), or [skip the live test](testing.md#skip-a-live-test-without-a-login).

Your own function throws this error with [`ctx.Unavailable(problem, fix)`](functions.md#unavailable).

## No login

`Main: ~{keyring-user(my-db)} failed: the entry of the keyring has no login.`

`keyring-user` found the entry, but the entry has no login. `??` replaces this error only with `FallbackOnFailure`. The text after `failed:` never shows the name of the entry or its password. An entry that does not exist is [No value](#no-value).

**Fix:** run the command in the error, with the name of the entry for `NAME` and the login for `LOGIN`. It stores the login and asks for the password. The command for macOS and Linux removes the old entry first, so have its password ready.

**Or:** write the login as plain text, and read only the password with `~{keyring(my-db)}`. See [The login](keyring.md#the-login).

## Several logins

`Main: ~{keyring-user(my-db)} failed: the keyring has entries with different logins for this service.`

On Linux several entries have the same service, but not the same login, or one of them has no login. Nobody can say which password belongs to which login.

**Fix:** remove the entries that you do not use, for example with Passwords and Keys (seahorse).

**Or:** write the login as plain text, and read its password with [two arguments](keyring.md#two-arguments): `~{keyring(my-db, app)}`.

## Content root

A function needs the folder of the application, and it is not known, is not an absolute path or does not exist. Git and a relative path in `file` need it, and a started command runs in it.

`??` replaces this error only with `FallbackOnFailure`.

**Fix:** when it is not set, call `AddExpressions` without an `ExpressionMode`: it finds the folder, with and without a host. When the folder is wrong, correct `o.ContentRoot`, or the content root of the host, for example the argument `--contentRoot`.

**Or:** set `o.ContentRoot` to the folder of the project, as an absolute path. See [Content root](environments.md#content-root).

## Command not found

A function starts a program that is not in `PATH`.

**Fix:** install the program and add its folder to `PATH`. Restart the terminal and the IDE after that.

**Or:** in your own function, use the absolute path. A `.cmd` or `.bat` file is not started, so use the `.exe`. See [Commands](functions.md#commands).

## Permissions unknown

On Linux or macOS, the runtime cannot tell who may execute the program that was found in `PATH`. So the program was not started. This happens only on a runtime older than .NET 7.

**Fix:** run the application on a [supported](README.md#supported-targets) version of .NET.

**Or:** in your own function, use the absolute path of the command.

## Syntax

`Database: the expression is wrong at position 7. The expression is not closed.`

A text starts with `~{` but is not a correct expression.

| Position points to | Often it is |
| --- | --- |
| the `~{` | the closing `}`, or a closing quote, is missing |
| a character inside | a comma, a bracket, a quote or a single vertical bar in text without quotes |
| an inner `~{` | an expression inside quotes, or more than 16 levels |
| the name of a function, a format or a schema | a name with a capital letter, a `_`, or a `-` at an end; see [Names](functions.md#names) |
| the name of the ninth format | more than 8 formats |

**Fix:** correct the expression. Put an argument with special characters in single quotes. See [Syntax](syntax.md).

**Or:** when the text is not an expression, write `~{{` for `~{`.

## Unknown function

No function has the name at this position. The name is not shown.

**Fix:** correct the name. A function in a schema needs its schema.

**Or:** add the function with `o.AddFunc` or add its extension. When the text is not an expression, write `~{{` for `~{`.

## Unknown format

The name at this position, after a vertical bar, is not a format. The name is not shown.

**Fix:** use one of the formats that the error lists. The [standard ones](formats.md#the-formats) are `conn`, `json`, `url`, `lower`, `upper`, `slug`, `trim`, `base64` and `unbase64`.

**Or:** add your own with [`o.AddFormat`](formats.md#your-own-format).

A second text is `the format 'slug' at position 9 is switched off`: the code has `o.UseTextFormats = false` or `o.UseEscapeFormats = false`. Remove this line, or add your own format with this name. See [Switch the standard formats off](formats.md#switch-the-standard-formats-off).

## Cycle

`L2: cycle: L1 -> L2 -> L1.`

Two or more keys read each other with `config(...)` or `var(...)`. The path starts and ends with the same key.

**Fix:** give one of the keys a value that does not read the others.

**Or:** move the common part to a new key, and read it from both.

## Config chain

`K33: the chain of keys that starts at 'K1' has more than 32 expressions inside of each other.`

A key reads another key with `config(...)` or `var(...)`, that key reads the next one, and so on. The error has the key where the library stopped, and the first key of the chain. A fallback does not hide this mistake.

Every level counts, also `~{f(~{config(K2)})}`, which has two. The limit keeps the application from a stack overflow, which nobody can catch. It is made for the smallest usual stack, a request of ASP.NET on .NET Framework.

**Fix:** write the value into a key that is nearer to the start of the chain.

**Or:** let the keys read one common key, not each other.

## Not local

`Database: ~{stand} is not allowed in the environment 'Production'. Local environments: Development.`

The value that counts has an expression, and the environment is not local. No function ran.

**Fix:** on a developer machine, set `DOTNET_ENVIRONMENT=Development`, and `ASPNETCORE_ENVIRONMENT` too when it is set. A console application without these variables runs as `Production`. In a real production environment, give the key a plain value, for example with an environment variable.

**Or:** for another environment than `Production`, add the environment with `o.LocalEnvironments.Add("Local")`, or call `o.ExpandEverywhere()`. A tool or a test can [pass `ExpressionMode.Expand`](builder.md#choose-the-mode-yourself). See [Environments and modes](environments.md).

When the call has found the environment and the host has another one, for example after `Sources.Clear()`, add the line `o.EnvironmentName = builder.Environment.EnvironmentName;` to the call. See [Say the environment yourself](environments.md#say-the-environment-yourself).

With `ExpressionMode.Reject` in the call, the text is `the mode is Reject, which replaces nothing`. A later call of `AddConfigurationExpressions` does not change that.

## Environment not certain

`AddExpressions found the environment 'Development', but a host can have another one`

Everything that `AddExpressions` found is local, but it cannot know if the host says the same. The sources of the host were removed or changed, the host has no defaults or has not read its environment yet, or the builder has a base path, a content root or variables like the one of a host. No function ran, and nothing of the call was added.

**Fix:** add the line `o.EnvironmentName = builder.Environment.EnvironmentName;` to the call. When the call is in `ConfigureHostConfiguration`, move it to `ConfigureAppConfiguration`.

**Or:** without a host, write `o.EnvironmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production";`. A tool or a test can [pass an `ExpressionMode`](builder.md#choose-the-mode-yourself). See [When it is not certain](environments.md#when-it-is-not-certain).

## Argument count

The expression has another number of arguments than the function takes.

**Fix:** change the arguments.

**Or:** put an argument with a comma in single quotes: `~{1pass('op://dev/Retail, old/password')}`.

## No value

The function has nothing for these arguments. For example, the environment variable is not set, the file does not exist or `HEAD` is detached.

**Fix:** set the value where the function reads it.

**Or:** add a fallback: `~{env(DB_NAME) ?? dev}`. "No value" is kept until the application ends, so restart it after you set the value.

An error for an inner expression names the inner one. Give it its own `??`.

For `~{branch}` and `~{ticket}` the error names the key `ConfigurationExpressions:GitBranch` and the reason: there is no git repository, `HEAD` is detached, or the branch has no ticket. For a ticket that is in the branch, set [`TicketStyles` or `TicketProjects`](git.md#ticket).

For `~{preset}` the error names the key that chooses the [preset](presets.md), because none is chosen.

For `~{keyring-user(my-db)}` the error has the command that stores the entry, with `NAME` for the name of the entry. The expression in the error shows this name as you wrote it, but never a quoted or computed one.

A key that `config` or `var` does not find is another error, [Key not set](#key-not-set).

## Key not set

`Main: ~{var(Domian)} has no value: the key ConfigurationExpressions:Vars:Domian is not set. Did you mean Domain?`

`config` or `var` reads a key that no source has. Often the name has a typo. So this error has its own id, and nobody takes it for a secret that is missing in a store. For `var` the error names a similar variable that is set or declared, when there is one.

**Fix:** correct the name, or add the key to a configuration source: `~{var(Domain)}` needs `ConfigurationExpressions:Vars:Domain`. With another [section name](variables.md#the-section-of-the-package) the error shows that one. When the code [declares the variable](variables.md#declare-a-variable), the error also shows its description.

**Or:** add a fallback: `~{var(Domain) ?? localhost}`.

When the name is in quotes or comes from another expression, the error does not show the key, because it can be a secret.

## Unused variable

`ConfigurationExpressions:Vars:local-postgre-server: no expression uses this variable. Did you mean local-postgres-server? Known: local-mssql-server, local-postgres-server.`

The file sets a variable, but no expression uses it and no code declares it. Often it is a typo: the real variable then keeps its old value, and nobody sees why. `VerifyExpressions()` finds it, also inside of a preset.

**Fix:** correct the name, or remove the line. **Source** has the file.

**Or:** when your code reads the variable, declare it with [`o.AddVar`](variables.md#declare-a-variable). Do this also for a read with [`ctx.ReadVariable`](functions.md#context): the check sees it only when the function runs, and the function does not run when a plain value is over its expression. When several applications share one `secrets.json`, set [`o.AllowUnusedVars = true`](variables.md#check-of-the-names).

## Unknown setting

`ConfigurationExpressions:Var: the package has no setting with this name. Did you mean Vars? Known: GitBranch, Preset, Presets, Vars.`

A key directly in the section of the package is wrong. The package knows `Vars`, `Presets`, `Preset` and `GitBranch`.

**Fix:** correct the name, or remove the line.

**Or:** move your own settings to another section. `AllowUnusedVars` does not allow this one.

## Empty variable name

`~{var('')}` has no name, or an expression inside of `var` gave an empty text. A fallback does not hide this mistake.

**Fix:** write the name of a key in the section `ConfigurationExpressions:Vars`: `~{var(Domain)}` reads `ConfigurationExpressions:Vars:Domain`.

**Or:** when an expression gives the name, find out why its result is empty. See [Variables](variables.md).

## Function failed

The function threw an exception. Only its type is shown, because its message can contain a secret.

**Fix:** debug the function.

**Or:** in your own function, catch the exception and throw [`ctx.Fail(problem, fix)`](functions.md#fail) with a text for the user.

## Format failed

`Host: ~{branch | slug} failed in its format 'slug': the value has no ASCII letter or digit.`

A format cannot use the value. The error names the format, not the value:

- `slug`: the value has no ASCII letter or digit. `??` does not help, because formats run after it.
- `unbase64`: the value is not correct base64, or its bytes are not a UTF-8 text.
- `base64`: the value has half of a character, which UTF-8 cannot write.
- Your own format threw an exception. Only its type is shown.

**Fix:** correct the value where the function reads it, or debug your own format.

**Or:** use another [format](formats.md).

## Timeout

`Main: ~{1pass(op://dev/retail/password)} took longer than 30 s.`

The function did not end in its time. A value that comes later is not used. A second text is `was not called: a function of the same extension took longer than 30 s`: after a timeout the other functions of the extension wait too.

**Fix:** check what the function waits for. Often a window asks for your approval behind the IDE.

**Or:** set a longer `FunctionTimeout` on the extension or on the options. A function that waits for a person can have no limit. See [Timeout](functions.md#timeout).

After the time of the timeout the next read tries again.

## Reads itself

A function reads a key of the configuration, and the value of that key needs the same call again. A fallback does not hide this mistake.

**Fix:** do not read this key inside the function.

**Or:** when the function does not read it, another thread runs the same call and takes too long. Check what it waits for, or set a longer `FunctionTimeout`. Without a limit (`Timeout.InfiniteTimeSpan`) the second thread waits for the result, and this error does not come.
