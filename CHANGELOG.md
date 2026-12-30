# Changelog

## 0.1.0-beta.2

### DragoAnt.Configuration.Expressions

**Breaking:**

- A name of a function, a format or a schema has only the letters `a` to `z`, digits and single `-` between them. Capital letters and `_` were allowed in beta 1. Now they are an error that suggests a correct name, such as `short-name` for `short_name`. Change the name in the code and in the values.
- A chain of `config(...)` can have 32 expressions inside of each other. Before, the limit was 100 keys, and deeply nested expressions could end the application with a stack overflow.
- The branch for a container or for CI is now the key `ConfigurationExpressions:GitBranch`, as an environment variable `ConfigurationExpressions__GitBranch`. The own variable of beta 1 is not read any more. Without a host, add the environment variables as a source before the expressions.

New and fixed:

- An extension can bring formats with `AddFormat`, and `Rename` also changes a format.
- `o.TextFormats = false` removes the standard formats `lower`, `upper`, `slug`, `trim`, `base64` and `unbase64`, and `o.EscapeFormats = false` removes `conn`, `json` and `url`. So your own format can have one of these names.
- `o.MustBeLast = true` makes every source that is added after the expressions an error, also one with plain values.
- The page [Formats](https://dragoant.github.io/Configuration/formats/) has a table of all standard formats with their limits.
- The doc comment of every public member says what happens in the special cases, and links to its section of the documentation.
- The page [Local settings in secrets.json](https://dragoant.github.io/Configuration/secrets-json/): how the user secrets file holds the settings of one machine without a plain secret, so that an agent may read and edit it.
- The skill has `check-secrets.cs`. It says which keys of a `secrets.json` can have a plain secret, and never shows a value. The skill tells an agent to run it first and to put local settings into this file.
- `~{keyring-user(my-db)}` gives the login of a keyring entry, so a connection string needs neither the login nor the password as plain text.
- A timeout while the Vault server sends its answer is always shown as a timeout.
- A command that writes more than 16 MB is always the same error, also when its exit code is not 0.
- Arguments that are too long for the system have their own error text.
- The error for a content root that is not an absolute path links to its section.
- The error for a later value of a computed key names an expression that is in the value of the shown key.
- Everything that the package reads for itself is in one section, `ConfigurationExpressions`. `o.SectionName` gives it another name, and an extension can choose the name for its applications.
- `~{var(Domain)}` reads the key `ConfigurationExpressions:Vars:Domain`, so a value is written once and used in many settings.
- `~{ticket}` in the Git extension gives the id of the task in the branch, and the formats `lower` and `upper` change its letters. Your own function `ticket` next to `GitExtension` is now a name conflict: rename or remove it.
- An expression can have up to 8 formats, such as `~{ticket | lower | conn}`, and the new formats are `slug`, `base64`, `unbase64` and `trim`. Your own format with the name of one of these six new formats is now a name conflict: rename it, or set `o.TextFormats = false`.
- `UsePresets()` lays one named section of `ConfigurationExpressions:Presets` over the other values, and `~{preset}` gives its name. The key `ConfigurationExpressions:Preset` chooses it, or another key with `UsePresets(key)`.
- A variable that no expression uses, and an unknown key in the section `ConfigurationExpressions`, are errors at the start. The error shows the source, the nearest name and all known names. `o.AllowUnusedVars = true` allows unused variables.
- `o.AddVar(name, description, defaultValue)` declares a variable that code reads, also in an extension.
- `ExpressionException.Code` has a stable id, which is the last part of the link in the error, and `Mistakes` lists every mistake with its id, key and text.
- A failed start of the host writes one entry with the level `Critical` to the log, with the id, the key, the source and the link of each mistake.
- An environment variable that nothing in the application names, such as a commit message in CI with the text `~{...}`, does not stop the start any more, and no function runs for it there. A read of its key works as before. To check such a key at the start, use a key with a section or put it into `appsettings.json` too.
- An error is always one line for each mistake, and more fixes name the exact line to write.

## 0.1.0-beta.1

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
