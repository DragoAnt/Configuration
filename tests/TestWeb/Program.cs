using DragoAnt.Configuration.Expressions;

var runs = 0;
var builder = WebApplication.CreateBuilder(args);
var call = builder.Configuration["Call"];
var isOnConfiguration = call is "configuration" or "cleared";
if (call == "cleared")
{
    builder.Configuration.Sources.Clear();
    builder.Configuration.AddJsonFile("appsettings.json").AddEnvironmentVariables();
}

if (isOnConfiguration)
    builder.Configuration.AddExpressions(AddOnePassword);
else
    builder.AddConfigurationExpressions(AddOnePassword);

var app = builder.Build();
if (isOnConfiguration)
    app.Configuration.VerifyExpressions();
app.MapGet("/db", (IConfiguration configuration) => configuration["ConnectionStrings:Main"]);
app.MapGet("/runs", () => runs);
app.MapGet("/environment", (IHostEnvironment environment) => environment.EnvironmentName);
app.Run();

void AddOnePassword(ExpressionOptions options) => options.AddFunc("1pass", (_, path) => $"hunter2 {path} {++runs}");

public partial class Program;
