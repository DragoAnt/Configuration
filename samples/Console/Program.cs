using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Database", "retail-~{stand}"),
        new("Orders", "https://orders-~{stand}.contoso.example"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50")) // must be last: values added below are not replaced
    .Build();

configuration.VerifyExpressions();
Console.WriteLine(configuration["Database"]);
Console.WriteLine(configuration["Orders"]);
