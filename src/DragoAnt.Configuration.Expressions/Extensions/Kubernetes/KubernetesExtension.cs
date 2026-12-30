namespace DragoAnt.Configuration.Expressions;

/// <summary>Reads the current context of <c>kubectl</c> and its namespace, without a call to the cluster.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/kubernetes/#the-first-value"/></remarks>
/// <example><code>o.AddExtension&lt;KubernetesExtension&gt;();</code></example>
public sealed class KubernetesExtension : ExpressionExtension<ExpressionContext>
{
    private const string Namespace = "namespace";
    private const string Context = "context";
    private const string DefaultNamespace = "default";

    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected internal override void AddBuiltIns() => AddFunc(Names.Kube, Read);

    private static string? Read(ExpressionContext context, string part) => part switch
    {
        Namespace => ReadConfig(context, "{.contexts[0].context.namespace}") is { Length: > 0 } name ? name : DefaultNamespace,
        Context => ReadConfig(context, "{.contexts[0].name}"),
        _ => throw context.Fail(
            "kube does not know this argument.",
            $"write ~{{{Names.Kube}({Namespace})}} or ~{{{Names.Kube}({Context})}}."),
    };

    private static string ReadConfig(ExpressionContext context, string path)
    {
        var output = context.WithTool(
            "kubectl",
            "install kubectl, then restart the terminal and the IDE, see https://dragoant.github.io/Configuration/kubernetes/.",
            () => context.RunCommand("kubectl", "config", "view", "--minify", "--output", $"jsonpath={path}"));
        return output ?? throw context.Fail(
            "kubectl shows no current context.",
            "choose one with 'kubectl config use-context', or correct the file that the variable KUBECONFIG names.");
    }

    /// <summary>The names of the functions of this extension, for a fallback or a test.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/kubernetes/#the-first-value"/></remarks>
    /// <example><code>kube.AddFallback(KubernetesExtension.Names.Kube, (ctx, part) => "default");</code></example>
    public static class Names
    {
        /// <summary>The current namespace or context, written as <c>~{kube(namespace)}</c> or <c>~{kube(context)}</c>.</summary>
        /// <remarks>
        /// A context without a namespace gives <c>default</c>. Another argument, or no current context, is an error:
        /// <see href="https://dragoant.github.io/Configuration/kubernetes/#errors"/>
        /// </remarks>
        /// <example><code>"Main": "http://api.~{kube(namespace)}.svc.cluster.local"</code></example>
        public const string Kube = "kube";
    }
}
