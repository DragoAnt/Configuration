var runs = 0;
var builder = WebApplication.CreateBuilder(args);
builder.AddConfigurationExpressions(o => o.AddFunc("1pass", (_, path) => $"hunter2 {path} {++runs}"));

var app = builder.Build();
app.MapGet("/db", (IConfiguration configuration) => configuration["ConnectionStrings:Main"]);
app.MapGet("/runs", () => runs);
app.Run();

public partial class Program;
