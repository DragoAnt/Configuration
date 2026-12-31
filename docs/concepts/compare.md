# Comparison

This page helps you to choose, also when the choice is another tool or package.

## What people use today

"In a longer text" means that the tool can put one secret into the middle of a value, such as the password into a connection string. "Follows the branch" means that the value changes with the git branch and nobody edits a file. We read this in the public documentation of the tools on 31 December 2026.

| Tool | Where the secret is | In a longer text | Follows the branch | What it needs | Works in production |
| --- | --- | --- | --- | --- | --- |
| This library | in a store, such as the keyring or 1Password; the file has a reference | yes | yes | a package and one call; for some stores their command | no, only in [local environments](../environments.md) by default |
| `dotnet user-secrets` | as plain text in `secrets.json`, outside of the project | no, it stores the whole value | no | the .NET SDK and a `UserSecretsId` in the project | no, it is made for development |
| environment variables | in the process, and where you set them, as plain text | no, .NET takes the text as it is | no | whoever starts the process sets them | yes |
| `launchSettings.json` | as plain text in a file of the project, often in git | no, .NET takes the text as it is | no | `dotnet run` or an IDE reads it | no, it is not published |
| `.env` files | as plain text in a file next to the project | depends on the tool that reads it | no | a tool or a package that reads it; .NET does not | depends on the tool |
| `op run` of 1Password | in 1Password; the variable or the `.env` file has a reference `op://...` | in an `.env` file, with its template syntax | only when a script sets a variable that the reference uses | the command `op`, which starts your application | possible with a service account |
| parameters of .NET Aspire | in the configuration of the AppHost, for example in its user secrets | yes, the AppHost can build a connection string from parameters | no | an AppHost project that starts your services | yes, the deployment asks for the value |
| the configuration provider of Azure Key Vault | in the vault | no, one secret is the whole value of one key | no | a package, one call, and a login for Azure at the start | yes |
| the configuration provider of AWS for Parameter Store | in AWS | no, one parameter is the whole value of one key | no | a package, one call, and a login for AWS at the start | yes |

You can combine them. `secrets.json`, `launchSettings.json` and environment variables are configuration sources, so an expression of this library works in their values too.

## Packages

**Date:** 2026-12-31. **Our version:** 1.0.0. The versions, dates, frameworks and licenses of the others come from their files on nuget.org. Something is wrong? Please [tell us](https://github.com/DragoAnt/Configuration/issues).

| Package | Version, date | .NET | License |
| --- | --- | --- | --- |
| [DragoAnt.Configuration.Expressions](https://github.com/DragoAnt/Configuration) | 1.0.0 | .NET Standard 2.0, .NET 10, .NET 11 | MIT |
| [ConfigurationSubstitutor](https://github.com/molinch/ConfigurationSubstitutor) | 1.5.1, 2023-03-22 | .NET Standard 2.0, .NET 6 | MIT |
| [Steeltoe.Configuration.Placeholder](https://steeltoe.io/) | 4.3.1, 2026-11-06 | .NET 8, .NET 10 | Apache-2.0 |
| [Workleap.Extensions.Configuration.Substitution](https://www.nuget.org/packages/Workleap.Extensions.Configuration.Substitution) | 1.2.39, 2026-12-13 | .NET Standard 2.0, .NET 8 | Apache-2.0 |
| [StackExchange.Utils.Configuration](https://github.com/StackExchange/StackExchange.Utils) | 0.1.12, 2022-09-23 | .NET Core 3.1 | MIT |
| [PetToys.TemplatedConfigurationProvider](https://github.com/pet-toys/templated-configuration-provider) | 10.3.0, 2026-08-27 | .NET 8, .NET 9, .NET 10 | Apache-2.0 |
| [Appy.Configuration.1Password](https://github.com/YellowLineParking/Appy.Configuration) | 2.0.0, 2026-12-11 | .NET 10 | MIT |
| [KeyInject](https://github.com/noncommunicado/KutCode.KeyInject) | 2.0.0, 2026-05-15 | .NET 5 to .NET 10 | Not checked |

## Features

We looked at these four for the design of this library, in December 2026. We did not look at everything, so some cells say "Not checked":

| Question | This library | ConfigurationSubstitutor | Steeltoe | PetToys | Appy 1Password |
| --- | --- | --- | --- | --- | --- |
| A value from another key | yes, `~{config(...)}` and `~{var(...)}` | yes | yes | yes | no |
| Functions with arguments | yes | no | no | no | no |
| Git branch, keyring of the system | yes | no | no | no | no |
| 1Password | yes | no | no | no | yes |
| An unknown name | always an error | an option | the text stays as it is | a strict mode | Not checked |
| A way to write the text itself | yes, `~{{` | Not checked | Not checked | an open issue | Not checked |

## When another one is the better choice

- **You have one plain local password and nothing else.** `dotnet user-secrets` is enough.
- **You start several services together.** .NET Aspire starts them and gives them their addresses and connection strings.
- **You need secrets in production.** Use the secret store itself, or a configuration provider for it.
- **You only want a value from another key.** ConfigurationSubstitutor, Steeltoe and PetToys do this too. Ours also replaces only in [local environments](../environments.md), unless you change it.
- **You want values replaced in production.** Ours is made for development. `ExpandEverywhere()` turns it on everywhere, but read [Security](security.md) first.
- **You already use Steeltoe.** Its package may be enough for you.

## What users of the others ask

These questions come from the issues of the other packages. The answers are for this library.

| Question | Where | Answer here |
| --- | --- | --- |
| Can an unknown name be an error? | [ConfigurationSubstitutor 2](https://github.com/molinch/ConfigurationSubstitutor/issues/2), [PetToys 20](https://github.com/pet-toys/templated-configuration-provider/issues/20) | It always is. The start of the host lists all of them. |
| How do I write the text itself? | [PetToys 21](https://github.com/pet-toys/templated-configuration-provider/issues/21) | `~{{` gives `~{`. |
| Does it work when a file is loaded again? | [PetToys 7](https://github.com/pet-toys/templated-configuration-provider/issues/7), [PetToys 13](https://github.com/pet-toys/templated-configuration-provider/issues/13) | Yes. The new text is replaced at the next read. |
| Does it work with `ConfigurationManager`? | [ConfigurationSubstitutor 9](https://github.com/molinch/ConfigurationSubstitutor/issues/9), [ConfigurationSubstitutor 19](https://github.com/molinch/ConfigurationSubstitutor/issues/19) | Yes. The tests run with it and with `ConfigurationBuilder`. |
| Can I use functions with arguments? | Steeltoe, issue 1345 | Yes, with [`AddFunc`](../functions.md). |
