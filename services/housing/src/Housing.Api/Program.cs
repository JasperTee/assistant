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
