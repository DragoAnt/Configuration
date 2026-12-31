using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Package.Tests;

/// <summary>Uses the packed packages as an application does.</summary>
public sealed class PackageTests
{
    private const string Engine = "DragoAnt.Configuration.Expressions";

    private const BindingFlags Declared =
        BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static TheoryData<string> Packages => [Engine, $"{Engine}.Aws", $"{Engine}.Azure"];

    [Fact]
    public void A_program_without_a_host_replaces_an_expression()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Database", "retail-~{stand | upper}"), new("Copy", "~{config(Database) | json}")])
            .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"))
            .Build();

        configuration.VerifyExpressions();

        configuration["Database"].Should().Be("retail-ABC-50");
        configuration["Copy"].Should().Be("retail-ABC-50");
    }

    [Fact]
    public async Task A_host_in_development_replaces_an_expression()
    {
        var token = TestContext.Current.CancellationToken;
        var builder = CreateHostBuilder("Development");
        builder.Configuration.AddExpressions(o => o.AddFunc("stand", _ => "abc-50"));
        using var host = builder.Build();
        host.Services.GetRequiredService<IConfiguration>().VerifyExpressions();

        await host.StartAsync(token);

        host.Services.GetRequiredService<IConfiguration>()["Database"].Should().Be("retail-abc-50");
        await host.StopAsync(token);
    }

    [Fact]
    public async Task An_expression_stops_the_start_of_a_host_in_production()
    {
        using var host = CreateHostBuilder("Production").AddConfigurationExpressions(o => o.AddFunc("stand", _ => "abc-50")).Build();

        var start = () => host.StartAsync(TestContext.Current.CancellationToken);

        var error = (await start.Should().ThrowAsync<ExpressionException>()).Which;
        error.Code.Should().Be("not-local");
        error.Keys.Should().Equal("Database");
    }

    [Fact]
    public void The_start_check_works_with_both_extensions()
    {
        var configuration = Build(new("Password", "plain"), new("Stand", "~{stand}"));

        configuration.FindExpressionMistakes().Should().BeEmpty();
        configuration["Stand"].Should().Be("abc-50");
    }

    [Theory]
    [InlineData("~{aws-secret(contoso, password, more)}", "it has 3 arguments")]
    [InlineData("~{azure-secret('not a vault', password)}", "the vault is not a name and not an https address")]
    public void A_function_of_an_extension_runs_without_a_call_to_the_network(string expression, string problem)
    {
        var configuration = Build(new KeyValuePair<string, string?>("Password", expression));

        var mistake = configuration.FindExpressionMistakes().Should().ContainSingle().Subject;

        mistake.Code.Should().Be("function-stopped");
        mistake.Message.Should().Contain(problem);
    }

    [Theory]
    [MemberData(nameof(Packages))]
    public void Every_type_and_every_method_loads(string package)
    {
        var types = Assembly.Load(package).GetTypes();

        types.Should().NotBeEmpty();
        foreach (var method in types.SelectMany(MethodsOf))
        {
            var load = () => RuntimeHelpers.PrepareMethod(method.MethodHandle, [.. TypeParametersOf(method).Select(FittingType)]);
            load.Should().NotThrow("{0}.{1} must load", method.DeclaringType, method.Name);
        }
    }

    // The test tools can bring an assembly that an application does not have, so a type that loads here is no proof.
    [Theory]
    [MemberData(nameof(Packages))]
    public void Every_referenced_assembly_comes_with_the_package_or_the_framework(string package)
    {
        RestoredPackages.FindAssemblies(package).Should().Contain(package);
        RestoredPackages.FindMissingReferences(package).Should().BeEmpty();
    }

    private static HostApplicationBuilder CreateHostBuilder(string environment)
    {
        var builder = Host.CreateApplicationBuilder([$"--environment={environment}"]);
        builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
        return builder;
    }

    private static IConfigurationRoot Build(params KeyValuePair<string, string?>[] values) => new ConfigurationBuilder()
        .AddInMemoryCollection(values)
        .AddExpressions(ExpressionMode.Expand, o => o
            .AddFunc("stand", _ => "abc-50")
            .AddExtension<AwsExtension>(aws => aws.Region = "eu-west-1")
            .AddExtension<AzureExtension>())
        .Build();

    private static IEnumerable<MethodBase> MethodsOf(Type type) => type.GetMethods(Declared)
        .Concat<MethodBase>(type.GetConstructors(Declared))
        .Where(method => !method.IsAbstract && (method.Attributes & MethodAttributes.PinvokeImpl) == 0
            && !(method.ContainsGenericParameters && IsPolyfill(type)));

    // The build for .NET Standard has this code of another package, and its generic methods need special type arguments.
    private static bool IsPolyfill(Type type) => type.Namespace?.Split('.')[0] is "Polyfills" or "System";

    private static IEnumerable<Type> TypeParametersOf(MethodBase method) => method.DeclaringType!.GetGenericArguments()
        .Concat(method.IsGenericMethodDefinition ? method.GetGenericArguments() : []);

    // A class or an interface fits its own constraint, but an abstract one does not fit new().
    private static RuntimeTypeHandle FittingType(Type parameter)
    {
        var attributes = parameter.GenericParameterAttributes;
        var type = attributes.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint) ? typeof(int)
            : attributes.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint) ? typeof(GitExtension)
            : parameter.GetGenericParameterConstraints().FirstOrDefault() ?? typeof(string);
        return type.TypeHandle;
    }
}
