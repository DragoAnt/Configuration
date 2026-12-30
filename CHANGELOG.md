# Changelog

## 0.1.0-beta.2

### DragoAnt.Configuration.Expressions

- The page [Local settings in secrets.json](https://dragoant.github.io/Configuration/secrets-json/): how the user secrets file holds the settings of one machine without a plain secret, so that an agent may read and edit it.
- The skill has `check-secrets.cs`. It says which keys of a `secrets.json` can have a plain secret, and never shows a value. The skill tells an agent to run it first and to put local settings into this file.
- Many deeply nested expressions in a chain of `config(...)` are an error. Before, they could end the application with a stack overflow.
- A timeout while the Vault server sends its answer is always shown as a timeout.
- A command that writes more than 16 MB is always the same error, also when its exit code is not 0.
- Arguments that are too long for the system have their own error text.
- The error for a content root that is not an absolute path links to its section.
- The error for a later value of a computed key names an expression that is in the value of the shown key.
- `~{var(Domain)}` reads the key `Vars:Domain`, so a value is written once and used in many settings.
- `~{ticket}` in the Git extension gives the id of the task in the branch, and the formats `lower` and `upper` change its letters. Your own function `ticket` next to `GitExtension`, or your own format with one of these names, is now a name conflict: rename or remove it.
- An expression can have up to 8 formats, such as `~{ticket | lower | conn}`, and the new formats are `slug`, `base64`, `unbase64` and `trim`. Your own format with one of these four names is now a name conflict: rename or remove it.
- `UsePresets("Preset")` lays one named section of `Presets` over the other values, and `~{preset}` gives its name.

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
