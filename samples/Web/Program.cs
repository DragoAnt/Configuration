using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
// Without FallbackOnFailure a computer that has no keyring at all, such as a build server, does not use the text after ??.
builder.Configuration.AddExpressions(o => o
    .UsePresets()
    .AddExtension<GitExtension>()
    .AddExtension<KeyringExtension>(keyring => keyring.FallbackOnFailure = true)); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/settings", (IConfiguration configuration) => new
{
    Database = configuration["Database"],
    Orders = configuration["Orders"],
    Login = configuration["Login"],
});
app.Run();
