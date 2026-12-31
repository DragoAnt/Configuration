# 1Password

Your settings file has a reference, and 1Password has the password:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;User ID=app;Password=~{1pass(op://dev/retail/password) | conn}"
  }
}
```

The reference is not a secret. You can commit it, and a tool or an agent that reads the file sees only the reference. A program that runs as you can still ask 1Password. Then 1Password asks you.

The steps for 1Password on this page come from its documentation, read on 2026-12-30 for the version 2.44.0 of the command-line tool. This library is not yet tested with a real account of 1Password, only with a stand-in that answers like `op`.

## What you need

A 1Password subscription, the desktop app, and the command-line tool `op`.

## Install

| System | Install the tool |
| --- | --- |
| Windows | `winget install 1password-cli` |
| macOS | `brew install 1password-cli` |
| Debian, Ubuntu | add the 1Password repository, then `sudo apt update && sudo apt install 1password-cli` |
| Fedora, Alpine, NixOS, by hand | [all ways to install](https://www.1password.dev/cli/get-started/) |

Open a new terminal and check it with `op --version`. Restart your IDE too: a program that was open before does not see the new `PATH`.

## Log in

Open and unlock the 1Password app, and select your account at the top of the sidebar. Then connect the tool:

| System | Steps |
| --- | --- |
| Windows | turn on **Windows Hello** in the app, then **Settings > Developer > Integrate with 1Password CLI** |
| macOS | **Settings > Developer > Integrate with 1Password CLI**; Touch ID is optional |
| Linux | **Settings > Security > Unlock using system authentication**, then **Settings > Developer > Integrate with 1Password CLI**; needs PolKit and a running authentication agent |

Check it with `op vault list`. 1Password asks you to approve. If it asks for a Secret Key, the integration is off. A company can block this setting.

## Store a value and copy its reference

Save the password in an item of 1Password. Open the menu of the field and choose **Copy Secret Reference**. It looks like this:

```text
op://<vault>/<item>/[section/]<field>
```

Check it in a terminal. This prints the password, so do it where nobody and no agent reads along:

```sh
op read "op://dev/retail/password"
```

- A reference with a comma, a bracket or a quote needs single quotes: `~{1pass('op://dev/Retail, old/password')}`.
- 1Password allows letters, digits, `-`, `_`, `.` and spaces in a reference. For a name with another character, use the ID of the item or the field.
- A one-time password: `~{1pass(op://dev/retail/one-time password?attribute=otp)}`. It is read once, when the application starts, and is old after 30 seconds.

## The first value

<!-- no-run: needs a web host and a 1Password account -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<OnePasswordExtension>(op =>
    {
        op.Account = "contoso.1password.com";           // only when you have several accounts
        op.FunctionTimeout = TimeSpan.FromSeconds(60);  // the default is 30 seconds
    })); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", () => "ok");
app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read. Start the application and approve the request. The start waits for you until the timeout.

| Setting | What it is | Default |
| --- | --- | --- |
| `Account` | the address or the ID of the account, when you have several | none: `op` chooses |
| `FunctionTimeout` | the [time](functions.md#timeout) that you have to approve | 30 seconds |

| Question | Answer |
| --- | --- |
| When does it ask? | When the application starts, because `VerifyExpressions()` reads all values. 1Password approves a program or a terminal, not one value. |
| How long is an approval good? | 10 minutes without use, at most 12 hours. Locking the app ends it at once. |
| Does a saved settings file ask again? | Not for the same reference. A value that was read stays until the application ends. |
| Is it used in production? | No. Expressions are replaced only in [local environments](environments.md). |

## When 1Password does not answer

This is an error, also with a `??`, so that you notice it. There are two ways to go on without 1Password. The first allows the text after `??`:

<!-- no-run: needs a web host and a 1Password account -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<OnePasswordExtension>(op => op.FallbackOnFailure = true)); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.Run();
```

The second is a fallback in code, which is asked before `??`:

<!-- no-run: needs a web host and a 1Password account -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<OnePasswordExtension>(op => op
        .AddFallback(OnePasswordExtension.Names.OnePass, (ctx, reference) => Environment.GetEnvironmentVariable("DB_PWD")))); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.Run();
```

The [log](logging.md) has one warning for each key and expression. The fallback [stays as long as the configuration lives](functions.md#fallbacks), also when you unlock 1Password later.

## Errors

| You see | Do |
| --- | --- |
| the command 'op' is not found | install it; restart the terminal and the IDE; the id is [`store-unavailable`](errors.md#store-unavailable) |
| the reference does not start with op:// | copy the reference again, with **Copy Secret Reference** |
| 1Password did not give the value | run `op read "REFERENCE"` in a terminal, with the text in the brackets of the expression: it prints the reason |
| took longer than 30 s | unlock 1Password, look for its window behind the IDE, or set a longer `FunctionTimeout` |
| `LostConnectionToApp`, `connectionreset` or "No accounts configured" in the terminal | restart the 1Password app; on Windows keep it in the notification area |

After an error, the next read tries again when the timeout is over. An application that failed at the start must be started again.

## Containers, servers and CI

There is no app that can ask you. Use a [service account](https://www.1password.dev/service-accounts/use-with-1password-cli/) with access to one vault:

1. Install `op` in the image.
2. Pass the token as `OP_SERVICE_ACCOUNT_TOKEN`. The token is a secret: give it with the secret store of the platform, never in a file of the repository.
3. Turn the expressions on, see [Containers and CI](containers.md#turn-the-expressions-on).

This was not tested.

**WSL:** the integration with the app does not work with a Linux `op` inside WSL. Run the application on Windows, or use a service account.

## Limits

- One line break at the end of a value is lost. For a value that needs it, such as some private keys, add it in your code.
- A missing item is an error, not "no value". The library treats every failure of `op` in the same way.
