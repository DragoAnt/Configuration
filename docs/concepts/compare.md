# Comparison

This page helps you to choose, also when the choice is another package.

**Date:** 2026-12-30. **Our version:** 0.1.0-beta.2. The versions, dates, frameworks and licenses of the others come from their files on nuget.org. "Not checked" means that we did not read it, not that it is missing. Something is wrong? Please [tell us](https://github.com/DragoAnt/Configuration/issues).

## Packages

| Package | Version, date | .NET | License | How it works | What changes for you | Agent skill |
| --- | --- | --- | --- | --- | --- | --- |
| [DragoAnt.Configuration.Expressions](https://github.com/DragoAnt/Configuration) | 0.1.0-beta.2, a beta | .NET Standard 2.0, .NET 10, .NET 11 | MIT | a provider at the end replaces `~{...}` when a value is read | one package, one call after the last source | yes |
| [ConfigurationSubstitutor](https://github.com/molinch/ConfigurationSubstitutor) | 1.5.1, 2023-03-22 | .NET Standard 2.0, .NET 6 | MIT | Not checked | Not checked | Not checked |
| [Steeltoe.Configuration.Placeholder](https://steeltoe.io/) | 4.3.1, 2026-11-06 | .NET 8, .NET 10 | Apache-2.0 | Not checked | Not checked | Not checked |
| [Workleap.Extensions.Configuration.Substitution](https://www.nuget.org/packages/Workleap.Extensions.Configuration.Substitution) | 1.2.39, 2026-12-13 | .NET Standard 2.0, .NET 8 | Apache-2.0 | Not checked | Not checked | Not checked |
| [StackExchange.Utils.Configuration](https://github.com/StackExchange/StackExchange.Utils) | 0.1.12, 2022-09-23 | .NET Core 3.1 | MIT | Not checked | Not checked | Not checked |
| [PetToys.TemplatedConfigurationProvider](https://github.com/pet-toys/templated-configuration-provider) | 10.3.0, 2026-08-27 | .NET 8, .NET 9, .NET 10 | Apache-2.0 | Not checked | Not checked | Not checked |
| [Appy.Configuration.1Password](https://github.com/YellowLineParking/Appy.Configuration) | 2.0.0, 2026-12-11 | .NET 10 | MIT | Not checked | Not checked | Not checked |
| [KeyInject](https://github.com/noncommunicado/KutCode.KeyInject) | 2.0.0, 2026-05-15 | .NET 5 to .NET 10 | Not checked | Not checked | Not checked | Not checked |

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
