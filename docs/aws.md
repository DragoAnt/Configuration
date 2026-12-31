# AWS

The settings file has the name of a secret, and AWS has the password:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;User ID=app;Password=~{aws-secret(contoso/db, password) | conn}"
  },
  "ApiKey": "~{aws-param(/contoso/api/key)}"
}
```

## What you need

- The package `DragoAnt.Configuration.Expressions.Aws`.
- An AWS account, and a login that may read the value.

```sh
dotnet add package DragoAnt.Configuration.Expressions.Aws
```

## Install

Install the [AWS CLI](https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html). You need it to log in. The library uses the AWS SDK for .NET and does not start the command.

## Log in

With your login of the AWS console, and the AWS CLI 2.32 or newer:

```sh
aws login --profile contoso-dev
```

With IAM Identity Center (SSO):

```sh
aws configure sso --profile contoso-dev
aws sso login --profile contoso-dev
```

`aws configure sso` is needed once. A profile with a key or with `role_arn` works too.

This library is not yet tested with a real account of AWS, so neither with `aws login` nor with SSO. The tests use a container and a small server that answers like AWS.

## Store a value

```sh
aws secretsmanager create-secret --name contoso/db --secret-string file://db.json --profile contoso-dev
aws ssm put-parameter --name /contoso/api/key --type SecureString --value abc-50 --profile contoso-dev
```

`db.json` has the fields: `{"user":"app","password":"abc-50"}`. Delete the file after that. The shell keeps the second command in its history, so use the AWS console for a real value.

## The first value

<!-- no-run: needs a web host and an AWS account -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<AwsExtension>(aws =>
    {
        aws.Profile = "contoso-dev";
        aws.Region = "eu-west-1";
    })); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", () => "ok");
app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read.

## Settings

| Setting | What it is | Without it |
| --- | --- | --- |
| `Profile` | the profile of the AWS CLI | the normal search of the AWS SDK: variables such as `AWS_ACCESS_KEY_ID` and `AWS_PROFILE`, then the profile `default` |
| `Region` | the region of the values | the region of `Profile`, then the normal search: `AWS_REGION`, the profile of the environment |
| `ServiceUrl` | the address of a [test container](#test-container) | AWS |

- `Profile` wins over the variables of the environment.
- Set `Profile` in the code only when the whole team uses the same name. Otherwise each developer sets `AWS_PROFILE`.
- The settings are used at the first call. A later change does nothing.

## aws-secret

`~{aws-secret(contoso/db)}` is the text of a secret in Secrets Manager. `~{aws-secret(contoso/db, password)}` is one field of a secret that is a JSON object.

- AWS also takes the ARN of a secret as its name. This was not tested here.
- A field that is not a text comes as JSON: `5432`, `true`.
- A secret or a field that does not exist has no value, so `??` works. A field that is `null` has no value too.
- A binary secret is an error.
- A [fallback in code](functions.md#fallbacks) for `aws-secret` needs `AddFallbackAny`, because the function takes one or two arguments.

## aws-param

`~{aws-param(/contoso/api/key)}` is a parameter of Parameter Store. A `SecureString` is decrypted. A parameter that does not exist has no value.

## Test container

Set `ServiceUrl` to use a container that answers like AWS. The tests of this library use [moto](https://github.com/getmoto/moto):

```sh
docker run -d -p 5001:5000 motoserver/moto:5.2.6
```

The port on your machine is 5001, because macOS often uses 5000 itself.

<!-- no-run: needs a container -->
```csharp
using DragoAnt.Configuration.Expressions;

// The container accepts every key, but the SDK needs one.
Environment.SetEnvironmentVariable("AWS_ACCESS_KEY_ID", "test");
Environment.SetEnvironmentVariable("AWS_SECRET_ACCESS_KEY", "test");

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Password", "~{aws-secret(contoso/db, password) ?? dev}")]);
builder.Configuration.AddExpressions(o => o
    .AddExtension<AwsExtension>(aws =>
    {
        aws.ServiceUrl = "http://localhost:5001";
        aws.Region = "eu-west-1";
    })); // must be last

Console.WriteLine(builder.Configuration["Password"]);
```

The variable `AWS_ENDPOINT_URL` of the AWS SDK works too.

## Errors

| You see | Do |
| --- | --- |
| no login was found | run `aws login` or `aws sso login`, and check the name in `Profile`; the id is [`store-unavailable`](errors.md#store-unavailable) |
| the call of AWS failed with `AmazonClientException` | the login is expired, or there is no region: run `aws login` or `aws sso login`, and set `Region`. For a profile with a role, log in to its source profile |
| failed with `ExpiredTokenException` | log in again with `aws login` or `aws sso login` |
| failed with `AccessDeniedException` | use an account that may read the value |
| failed with `DecryptionFailure` | ask for the right to use the key of the secret |
| the secret is not a JSON object | write `~{aws-secret(name)}` without a field |
| the secret is binary | store it as text |
| it has 3 arguments | write `~{aws-secret(name)}` or `~{aws-secret(name, field)}`; quote a name that has a comma |
| AWS answered without a value | check the value in AWS, and `ServiceUrl` or `AWS_ENDPOINT_URL`: something else may answer there |
| took longer than 30 s | check the network and the login, or set a longer [`FunctionTimeout`](functions.md#timeout) |
| has no value | check the name and the region: a secret belongs to one region |

A missing login and a profile that does not exist have the id [`store-unavailable`](errors.md#store-unavailable). A login that is expired or refused, a profile that is not complete and a missing region are [`function-stopped`](errors.md#function-stopped).

An error shows only the code of AWS, never its message. `??` hides an error only with [`FallbackOnFailure`](functions.md#fallbacks). A server error is tried one more time.

## Containers and CI

Without `Profile`, the AWS SDK finds a key in the variables or the role of the machine. So leave `Profile` empty there, set `AWS_REGION`, and [turn the expressions on](containers.md#turn-the-expressions-on). The key in the variables was tested, the role of a machine was not.

## Limits

- **Version of the SDK.** The package uses the 4.0 line of the AWS SDK for .NET, because 4.1 brings a warning into every build for .NET 9 and older. Your project can choose a newer version with its own `PackageReference`. A newer version was not tested.
- An older version of a secret cannot be chosen.
- A value is read once and stays as long as the configuration lives, in an application until it ends.
