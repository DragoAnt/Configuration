# Changelog

## 0.1.0-beta.2

- `~{ticket}` in the Git extension gives the id of the task in the branch, and the formats `lower` and `upper` change its letters. Your own function `ticket` next to `GitExtension`, or your own format with one of these names, is now a name conflict: rename or remove it.
- An expression can have up to 8 formats, such as `~{ticket | lower | conn}`, and the new formats are `slug`, `base64`, `unbase64` and `trim`. Your own format with one of these four names is now a name conflict: rename or remove it.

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
