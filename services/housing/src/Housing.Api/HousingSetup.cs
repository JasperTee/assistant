using Housing.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Housing.Api;

/// <summary>
/// Wires the rings together (ADR-05, ADR-46): one database context per call, shared by the repositories, the small tasks and the
/// workflows of that call, so a workflow's steps save once.
/// </summary>
public static class HousingSetup
{
    /// <summary>The connection string's name: "ConnectionStrings:Housing" (user secrets) or "ConnectionStrings__Housing" (Docker).</summary>
    public const string ConnectionName = "Housing";

    /// <summary>The field key's setting: 32 random bytes in base64, "Housing:FieldKey" or "Housing__FieldKey" (ADR-20).</summary>
    public const string FieldKeySetting = "Housing:FieldKey";

    /// <summary>The new field key, set only to run "rotate-field-key": "Housing:NewFieldKey" or "Housing__NewFieldKey" (ADR-51).</summary>
    public const string NewFieldKeySetting = "Housing:NewFieldKey";

    /// <summary>The command that changes the field key, with the service stopped (docs/operations.md).</summary>
    public const string RotateFieldKey = "rotate-field-key";

    /// <summary>Add the database, the repositories, the small tasks and the workflows.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Where the connection string and the field key come from; never the repository.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddHousing(this IServiceCollection services, IConfiguration configuration)
    {
        string connectionString = configuration.GetConnectionString(ConnectionName)
            ?? throw new InvalidOperationException($"Set the connection string \"{ConnectionName}\" in user secrets or the environment.");
        string fieldKey = configuration[FieldKeySetting]
            ?? throw new InvalidOperationException($"Set \"{FieldKeySetting}\" (32 random bytes in base64) in user secrets or the environment.");

        services.AddSingleton(new FieldCipher(Convert.FromBase64String(fieldKey)));
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<HousingDbContext>(options => HousingDbContext.Configure(options, connectionString));

        services.AddScoped<IAreaRepository, PostgresAreaRepository>();
        services.AddScoped<IRoomRepository, PostgresRoomRepository>();
        services.AddScoped<IPersonRepository, PostgresPersonRepository>();
        services.AddScoped<IDocumentRepository, PostgresDocumentRepository>();
        services.AddScoped<IInvoiceRepository, PostgresInvoiceRepository>();
        services.AddScoped<IAuditLog, PostgresAuditLog>();
        services.AddScoped<IUnitOfWork, PostgresUnitOfWork>();
        services.AddScoped<OwnerLock>();

        services.AddScoped<RoomService>();
        services.AddScoped<PersonService>();
        services.AddScoped<InvoiceService>();

        services.AddScoped<BillingWorkflow>();
        services.AddScoped<TenancyWorkflow>();
        services.AddScoped<RetentionWorkflow>();
        services.AddScoped<QueryWorkflow>();
        return services;
    }
}
