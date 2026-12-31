# Contributing

Questions, ideas and small examples are welcome in the [issues](https://github.com/DragoAnt/Configuration/issues). For a larger change, open an issue first.

## Build and test

You need the .NET SDK that [global.json](global.json) names, and the runtimes of .NET 9 and .NET 10. The tests run on .NET 9, 10 and 11, and on Windows also on .NET Framework 4.8. .NET 9 and .NET Framework test the build for .NET Standard.

```sh
dotnet build Configuration.slnx
dotnet test --solution Configuration.slnx
```

- Some tests start a container. Without Docker they are skipped. They run on .NET 11, and those of the engine also on .NET 9.
- Some tests need `git`, and the tests of `kube` need `kubectl`.
- The tests of a keyring run on their own system: Windows, macOS or Linux.
- No test needs an account of 1Password, AWS or Azure.

`tests/DragoAnt.Configuration.Expressions.Package.Tests` is not in the solution, because it installs the packed packages. CI runs it with the packages of each build. To run it here, use a new version each time, because NuGet keeps the old one in its cache:

```sh
dotnet pack Configuration.slnx -c Release -p:Version=0.2.0-try.1 -o packages
dotnet test --project tests/DragoAnt.Configuration.Expressions.Package.Tests -p:Version=0.2.0-try.1 -p:RestoreAdditionalProjectSources=../../packages
```

The tests use [xUnit v3](https://xunit.net/docs/getting-started/v3/cmdline) on the [Microsoft Testing Platform](https://learn.microsoft.com/dotnet/core/testing/microsoft-testing-platform-intro) and [AwesomeAssertions](https://github.com/AwesomeAssertions/AwesomeAssertions). The build uses [DragoAnt.Build.Sdk.Own](https://github.com/DragoAnt/Build.Sdk.Own), our settings on top of [DragoAnt.Build.Sdk](https://github.com/DragoAnt/Build.Sdk).

## Where to look

The engine is in `src/DragoAnt.Configuration.Expressions`.

| You want | Look at |
| --- | --- |
| to change the grammar | `Parsing/TemplateParser.cs`, `TemplateParserTests.cs` |
| to see how a value is replaced | `Evaluation/TemplateEvaluator.cs` |
| to see how a function is called, with its time limit and its fallback | `Evaluation/FunctionCaller.cs` |
| to see how long a result is kept | `Evaluation/ResultCache.cs` |
| to change or add an error | `Errors.cs`, or `Errors.Registration.cs` for a mistake in a call, and its section in `docs/errors.md` and in `errors.md` of the skill |
| to change the registration of names | `Registration/FunctionRegistry.cs` |
| to change a standard format | `Registration/TextFormatsExtension.cs`, `Registration/EscapeFormatsExtension.cs`, `FormatTests.cs`, and the table in `docs/formats.md` |
| to see how the provider answers a read | `Provider/ExpressionConfigurationProvider.cs` |
| to change the check at the start of the host | `Hosting/ExpressionVerifier.cs`, and `Hosting/NameCheck.cs` for the names of the variables, `Hosting/ForeignKeys.cs` for the environment variables that are never replaced |
| to change an extension | `Extensions/<Name>/`, with its tests in the same folder of the test project |
| to add something that .NET Standard does not have | `Compatibility/`, the only folder with code for one target |
| to change AWS or Azure | `src/DragoAnt.Configuration.Expressions.Aws`, `src/DragoAnt.Configuration.Expressions.Azure` |
| to change the documentation | `docs/`, and `mkdocs.yml` for the menu |

## Rules

- **Secrets.** An error or a log entry never shows a result, the message of an exception, a fallback, a quoted argument or the text of an unknown function. Add a test for it.
- **Errors.** Every error text ends with `Fix:` and `Docs:`. The link needs a section in `docs/errors.md`, and its last part is the `Code` of the exception. Do not change a code: programs and agents read it.
- **The codes and the public API change only on purpose.** Two tests in `PublicApiTests.cs` compare them with a list, and a difference is shown as `+` for a new line and `-` for a missing one. For a code, change the list `Codes` in this file. For a type or a member, change the lines in `PublicApi.txt` next to it. Name each change in the changelog, and put a removed or changed line under Breaking.
- **Doc comments.** Every public member has one sentence, one example and a link to its section on the site.
- **Versions.** Before 1.0.0 a minor version can change the API: the public types, the syntax, the names and meaning of functions, formats, setting keys and options, their defaults, and the error ids. The changelog says how to adapt, and it names new functions, formats and options. When an application has its own function or format with the new name, the start fails with `name-conflict`, and the error says how to rename yours or to switch the new one off.
- **Dependencies.** An extension that needs a new package gets its own package. The engine gets no new dependency.
- **The call in an example.** An example starts with the application builder and calls `AddExpressions` on its configuration, last. A test fails when a source comes after it, unless the comment `// added later on purpose` says why.
- **Examples.** A `csharp` block in the documentation is a complete program, and the `// ` lines after `Console.WriteLine` are its output. It starts as in [The examples](docs/README.md#the-examples). Use `ConfigurationBuilder` only where the text is about a program without a host or a test without an application, and say so there. Show only the lines that the page is about. Use invented names, such as contoso and Robin Poe.
