using Housing.Api;
using Housing.Api.Rpcs;
using Microsoft.EntityFrameworkCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.Services.AddHousing(builder.Configuration);
// errors outermost, so a call undone by the owner lock's transaction still answers with its rule
builder.Services.AddGrpc(options =>
{
    options.Interceptors.Add<ErrorInterceptor>();
    options.Interceptors.Add<OwnerLockInterceptor>();
});
builder.Services.AddGrpcHealthChecks().AddDbContextCheck<HousingDbContext>();

WebApplication app = builder.Build();

// one instance on one server: it brings the database up to date before taking calls
await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<HousingDbContext>().Database.MigrateAsync();
}

// "rotate-field-key": encrypt every personal field again with Housing:NewFieldKey, then stop (ADR-51)
if (args is [HousingSetup.RotateFieldKey])
{
    string newKey = app.Configuration[HousingSetup.NewFieldKeySetting]
        ?? throw new InvalidOperationException($"Set \"{HousingSetup.NewFieldKeySetting}\" (32 random bytes in base64) to change the field key.");
    if (newKey == app.Configuration[HousingSetup.FieldKeySetting])
    {
        throw new InvalidOperationException("The new field key is the one in use.");
    }

    await using AsyncServiceScope rotation = app.Services.CreateAsyncScope();
    int count = await FieldKeyRotation.RotateAsync(
        rotation.ServiceProvider.GetRequiredService<HousingDbContext>(),
        app.Services.GetRequiredService<FieldCipher>(),
        new FieldCipher(Convert.FromBase64String(newKey)),
        CancellationToken.None);
    await Console.Out.WriteLineAsync($"Encrypted {count} values again with the new field key; put it in place of the old one.");
    return;
}

// workflows first: the app lists them first in its LLM's tools (ADR-42)
app.MapGrpcService<BillingRpc>();
app.MapGrpcService<TenancyRpc>();
app.MapGrpcService<RetentionRpc>();
app.MapGrpcService<QueriesRpc>();
app.MapGrpcService<RoomsRpc>();
app.MapGrpcService<InvoicesRpc>();
app.MapGrpcService<PeopleRpc>();
app.MapGrpcHealthChecksService();

await app.RunAsync();

/// <summary>The service's entry point; public so the tests can start it in memory.</summary>
public partial class Program;
