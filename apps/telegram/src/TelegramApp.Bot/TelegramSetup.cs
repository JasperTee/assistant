using Grpc.Net.Client;
using TelegramApp.Infrastructure.Bills;
using Microsoft.EntityFrameworkCore;

namespace TelegramApp.Bot;

/// <summary>Wires the rings together (ADR-05, ADR-56).</summary>
public static class TelegramSetup
{
    /// <summary>The connection string's name: "ConnectionStrings:Telegram" (user secrets) or "ConnectionStrings__Telegram" (Docker).</summary>
    public const string ConnectionName = "Telegram";

    /// <summary>The Housing bot's token.</summary>
    public const string HousingTokenSetting = "Telegram:HousingToken";

    /// <summary>The owner's Telegram user id: the bots answer only them.</summary>
    public const string OwnerIdSetting = "Telegram:OwnerId";

    /// <summary>The key of Claude's API.</summary>
    public const string ApiKeySetting = "Anthropic:ApiKey";

    /// <summary>The most the LLM may cost in a month, in the provider's currency.</summary>
    public const string MonthlyLimitSetting = "Llm:MonthlyLimit";

    /// <summary>Where the housing service listens.</summary>
    public const string HousingAddressSetting = "Housing:Address";

    /// <summary>The folder of the owner's workbook (ADR-62).</summary>
    public const string WorkbookFolderSetting = "Workbook:Folder";

    // the workbook's question gets everything the service keeps, which grows past gRPC's 4 MB
    private const int LargestReply = 64 * 1024 * 1024;

    /// <summary>Add the database, the clients and the bots.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Where the settings and the secrets come from; never the repository.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddTelegramApp(this IServiceCollection services, IConfiguration configuration)
    {
        string connectionString = configuration.GetConnectionString(ConnectionName) is { Length: > 0 } connection ? connection : throw Missing($"ConnectionStrings:{ConnectionName}");
        string token = Required(configuration, HousingTokenSetting);
        long ownerId = configuration.GetValue<long?>(OwnerIdSetting) is > 0 and { } id ? id : throw Missing(OwnerIdSetting);
        string apiKey = Required(configuration, ApiKeySetting);
        decimal monthlyLimit = configuration.GetValue<decimal?>(MonthlyLimitSetting) is > 0 and { } limit ? limit : throw Missing(MonthlyLimitSetting);
        string folder = Required(configuration, WorkbookFolderSetting);

        services.AddSingleton(TimeProvider.System);
        services.AddDbContextFactory<TelegramDbContext>(options => TelegramDbContext.Configure(options, connectionString));
        services.AddSingleton<IHandledUpdates, PostgresHandledUpdates>();
        services.AddSingleton<ILlmSpending, PostgresLlmSpending>();
        services.AddSingleton<ITranslations, PostgresTranslations>();
        services.AddSingleton<ILlmProvider>(_ => new ClaudeLlmProvider(apiKey, new HttpClient()));
        services.AddSingleton(provider => new LimitedLlm(
            provider.GetRequiredService<ILlmProvider>(), provider.GetRequiredService<ILlmSpending>(), monthlyLimit, provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton(provider => new Words(
            provider.GetRequiredService<ITranslations>(), provider.GetRequiredService<LimitedLlm>(),
            provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ILogger<Words>>()));
        services.AddSingleton(_ => GrpcChannel.ForAddress(Required(configuration, HousingAddressSetting), new GrpcChannelOptions { MaxReceiveMessageSize = LargestReply }));
        services.AddSingleton<IHousing>(provider => new GrpcHousing(provider.GetRequiredService<GrpcChannel>()));
        services.AddSingleton<IHousingOwner, PostgresHousingOwner>();
        services.AddSingleton<IWorkbook>(provider => new HousingWorkbook(
            provider.GetRequiredService<GrpcChannel>().CreateCallInvoker(), provider.GetRequiredService<IHousingOwner>(), folder,
            TimeZoneInfo.Local, provider.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IBilling>(provider => new HousingBilling(
            provider.GetRequiredService<GrpcChannel>().CreateCallInvoker(), provider.GetRequiredService<IHousingOwner>()));
        // the invoice images live next to the workbook, in their own folder (ADR-52)
        services.AddSingleton<IInvoiceImages>(_ => new InvoiceImages(Path.Combine(folder, "invoices")));
        services.AddSingleton(provider => new HousingBot(
            new TelegramClient(token, new HttpClient()),
            provider.GetRequiredService<IHandledUpdates>(),
            provider.GetRequiredService<IHousing>(),
            provider.GetRequiredService<IWorkbook>(),
            provider.GetRequiredService<IBilling>(),
            provider.GetRequiredService<IInvoiceImages>(),
            provider.GetRequiredService<IHousingOwner>(),
            provider.GetRequiredService<LimitedLlm>(),
            provider.GetRequiredService<Words>(),
            new ShortMemory(provider.GetRequiredService<TimeProvider>()),
            ownerId,
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<HousingBot>>()));
        services.AddHostedService<BotWorker>();
        return services;
    }

    private static string Required(IConfiguration configuration, string name) =>
        configuration[name] is { Length: > 0 } value ? value : throw Missing(name);

    private static InvalidOperationException Missing(string name) =>
        new InvalidOperationException($"Set \"{name}\" in user secrets or the environment.");
}
