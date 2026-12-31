# DragoAnt.Configuration.Expressions.Aws

Write `~{aws-secret(name)}` or `~{aws-param(name)}` in a value of `secrets.json` or `appsettings.Development.json`, and .NET configuration replaces it with the value from AWS Secrets Manager or Parameter Store when the value is read. It uses the login of the AWS CLI.

[Documentation](https://dragoant.github.io/Configuration/aws/) · [Release notes](https://github.com/DragoAnt/Configuration/releases) · [Issues](https://github.com/DragoAnt/Configuration/issues)

## Use it

```sh
dotnet add package DragoAnt.Configuration.Expressions.Aws
aws login --profile contoso-dev
```

`aws login` needs the AWS CLI 2.32 or newer. With IAM Identity Center, run `aws sso login --profile contoso-dev`.

`appsettings.Development.json`:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;Password=~{aws-secret(contoso/db, password) | conn}"
  }
}
```

`Program.cs`. `CreateBuilder` has already added the settings files, the user secrets and the environment variables, so only the last call is left:

<!-- no-run: needs an account of AWS -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<AwsExtension>(aws => aws.Profile = "contoso-dev")); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read. In a worker, write `builder.Configuration.VerifyExpressions()` after `Build()`.

A test needs no AWS account. A plain value from a later source wins over the expression, and AWS is not called:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Password", "~{aws-secret(contoso/db, password)}")]);
builder.Configuration.AddExpressions(o => o.AddExtension<AwsExtension>(aws => aws.Profile = "contoso-dev")); // must be last

// added later on purpose: the plain value of the test wins
builder.Configuration.AddInMemoryCollection([new("Password", "test-password")]);

Console.WriteLine(builder.Configuration["Password"]);
// test-password
```

## Functions

| Write | Value |
| --- | --- |
| `~{aws-secret(contoso/db)}` | the text of a secret |
| `~{aws-secret(contoso/db, password)}` | one field of a secret that is a JSON object |
| `~{aws-param(/contoso/db/password)}` | a parameter, decrypted |

## Good to know

- **Settings.** `Profile`, `Region`, and `ServiceUrl` for a test container. [Settings](https://dragoant.github.io/Configuration/aws/#settings)
- **Environments.** Expressions are replaced only in `Development`. [Environments](https://dragoant.github.io/Configuration/environments/)
- **AWS SDK.** The package uses the 4.0 line of the AWS SDK for .NET. Your project can choose a newer version.

License: MIT.
