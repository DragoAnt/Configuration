# Keyring

One entry in the keyring of your system has the login and the password, and the settings file has only the name of the entry:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;User Id=~{keyring-user(my-db) | conn}; Password=~{keyring(my-db) | conn}"
  }
}
```

The argument is the name that you choose when you store the entry. `keyring-user` gives its [login](#the-login), and `keyring` its password. For an entry of one user, see [Two arguments](#two-arguments).

| System | Keyring |
| --- | --- |
| Windows | Credential Manager, a generic credential |
| macOS | Keychain, a generic password |
| Linux | Secret Service, for example GNOME Keyring |

## What you need

Windows and macOS need nothing to install.

Linux needs the command `secret-tool` and a running keyring:

| System | Install |
| --- | --- |
| Debian, Ubuntu | `sudo apt install libsecret-tools` |
| Fedora | `sudo dnf install libsecret` |
| Alpine | `apk add libsecret` |

A session without a language, such as `LC_ALL=C`, works too: a name and a login can have any letter.

## Log in

The keyring is normally open when you are logged in to the desktop. When it is locked, you get an error:

- macOS: run `security unlock-keychain` in a terminal.
- Linux: unlock it in Passwords and Keys (seahorse), or log in to the desktop again.

macOS can ask if the application may read the entry. Allow it.

## Store a value

With the command of the system. Each one asks for the password, so it does not stay in the history of the shell:

```powershell
cmdkey /generic:my-db /user:app /pass
```

```sh
# macOS
security add-generic-password -s my-db -a app -w

# Linux
secret-tool store --label=my-db service my-db username app
```

`app` is the login. When you read only the password, any text is right there, and on Linux you can leave `username app` out.

The tests of this library write entries with the interface of Windows, with `security` and with `secret-tool`. `cmdkey` and the Python tool were not tested.

## The first value

<!-- no-run: needs a web host and an entry in the keyring -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<KeyringExtension>()); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", () => "ok");
app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read.

An entry that does not exist has no value, so `??` works: `~{keyring(my-db) ?? dev}`. A locked keyring is an error, and `??` hides it only with [`FallbackOnFailure`](functions.md#fallbacks).

A fallback in code for `keyring` needs `AddFallbackAny`, because the function takes one or two arguments: `keyring.AddFallbackAny(KeyringExtension.Names.Keyring, (ctx, arguments) => "dev")`.

## The login

`~{keyring-user(my-db)}` gives the login of the entry `my-db`:

| System | What it reads |
| --- | --- |
| Windows | the user name of the credential |
| macOS | the account of the entry |
| Linux | the attribute `username` of the entry |

- **An entry that does not exist has no value**, the same as with `keyring`. So `??` works for both: `~{keyring-user(my-db) ?? app}`. Without `??` it is an [error](errors.md#no-value) with the command that stores the entry.
- **An entry without a login is an [error](errors.md#no-login)**, and `??` hides it only with `FallbackOnFailure`. The error has the command that stores the login.
- **Different logins for one name are an [error](errors.md#several-logins) on Linux.** An entry without a login next to one with a login counts too. macOS gives the first entry and does not say that there are more. On Windows a name has only one entry.
- **The login is not a secret, but the library does not print it**, not in the log and not in an error.
- **The password is not needed for it.** On macOS the library does not read it. On Linux, `secret-tool` always prints it next to the login, and the library does not keep or show this output.

## Two arguments

`~{keyring(contoso, Robin Poe)}` reads the entry of the service `contoso` for the user `Robin Poe`. Use it in two cases:

- **One service has several users.** With one argument, Linux gives one of the entries, and no rule says which one: not always the first, and not always the newest. macOS with several entries was not tested.
- **The entry was made by the Python tool [keyring](https://pypi.org/project/keyring/).** It always stores a service and a user, with the same command on every system: `keyring set contoso "Robin Poe"`.

Store an entry with a user in this way:

```powershell
cmdkey /generic:contoso /user:"Robin Poe" /pass
```

```sh
# macOS
security add-generic-password -s contoso -a "Robin Poe" -w

# Linux
secret-tool store --label=contoso service contoso username "Robin Poe"
```

On Windows an entry is found by its name, `contoso`. When that entry has another user, the entry `Robin Poe@contoso` is tried. The Python tool stores a second user in this way.

## Errors

| You see | Do |
| --- | --- |
| has no value | check the name, or the service and the user; upper and lower case can matter |
| it has 3 arguments | write `~{keyring(name)}` or `~{keyring(service, user)}`; quote a name that has a comma |
| the name is empty, the service or the user is empty | write the missing text |
| has no value: the entry of the keyring does not exist | run the command in the error, or add a fallback with `??` |
| the entry of the keyring has no login | run the command in the error, see [No login](errors.md#no-login) |
| the keyring has entries with different logins (Linux) | keep one of them, see [Several logins](errors.md#several-logins) |
| the keyring is locked (Linux) | unlock it with Passwords and Keys (seahorse), or log in to the desktop again |
| the keyring did not give the entry (Linux) | run `secret-tool lookup service NAME` in a terminal, for two arguments with `username LOGIN` after it: it prints the reason, or the password |
| the command 'secret-tool' is not found (Linux) | install the package from the table above |
| no keyring service runs in this session (Linux) | run the application in a desktop session with a keyring, or use another function there, such as [`file` or `env`](environment.md) |
| the keychain did not give the entry (macOS) | run `security unlock-keychain`, and allow the access |
| Windows did not give the entry | look for it under Windows Credentials, Generic Credentials, as the user who runs the application |
| the entry has no text that can be read (Windows), the entry is not text in UTF-8 (macOS) | store the password again as text |
| this system has no keyring that can be read | use another function there, such as [`file` or `env`](environment.md) |
| this logon session has no Windows credentials | run the application in the session of a user, not over a network logon |

A missing `secret-tool`, a system without a keyring, a Linux session without a keyring service, as on a server, and a Windows session without credentials have the id `store-unavailable`, so a program can tell them from a locked keyring. See [Store unavailable](errors.md#store-unavailable).

## Containers and CI

A container usually has no keyring. Use [`file` or `env`](containers.md) there.

## Limits

- **Windows does not say how a text was stored.** The library decides between UTF-8 and UTF-16. A text without ASCII characters, for example Chinese, Japanese or Hindi, may be read wrongly: 你好 in UTF-16 comes back as four other characters. Add an ASCII letter or digit to such a password. A UTF-8 text that a program stored with a final zero byte may also be read wrongly.
- **KeePassXC** can be the Secret Service on Linux. When it is locked, an entry may look missing instead of locked. This was not tested.
- Every program that runs as you can read the keyring when it is open. [Security](concepts/security.md) says more.
