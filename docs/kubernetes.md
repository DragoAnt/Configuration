# Kubernetes

`~{kube(namespace)}` is the namespace of your current context, and `~{kube(context)}` is the name of the context:

```jsonc
{
  "Api": "http://api.~{kube(namespace)}.svc.cluster.local",
  "Queue": "orders-~{kube(context)}"
}
```

The library asks `kubectl` for its settings. It does not call the cluster.

## What you need

The command [kubectl](https://kubernetes.io/docs/tasks/tools/) in `PATH`, and a current context:

```sh
kubectl config use-context dev
kubectl config set-context --current --namespace=abc-50
```

## The first value

<!-- no-run: needs a web host and kubectl -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<KubernetesExtension>()); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", () => "ok");
app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read.

A context without a namespace gives `default`, the same as `kubectl` uses.

## Errors

| You see | Do |
| --- | --- |
| kubectl shows no current context | choose one with `kubectl config use-context`, or correct the file that the variable `KUBECONFIG` names |
| kube does not know this argument | write `namespace` or `context`, in lower case |
| the command 'kubectl' is not found | install it and restart the terminal and the IDE; the id is [`store-unavailable`](errors.md#store-unavailable) |

`??` hides these errors only with [`FallbackOnFailure`](functions.md#fallbacks).

## Containers and CI

An application inside the cluster usually has no `kubectl`. Let Kubernetes give the namespace as an environment variable, and use a plain key for it.

## Limits

- Only the namespace and the name of the context. The library does not read a secret or a config map from the cluster.
- The context is read once. After `kubectl config use-context`, restart the application.
- The address of a service inside the cluster works from your machine only when your network leads there, for example through a tunnel.
