namespace TelegramApp.Infrastructure.Database;

/// <summary>The app's own database, in PostgreSQL (ADR-56): only what it must remember across a restart, never what a message said.</summary>
/// <param name="options">Options made with <see cref="Configure"/>.</param>
public sealed class TelegramDbContext(DbContextOptions<TelegramDbContext> options) : DbContext(options)
{
    /// <summary>The updates each bot has taken in the last days.</summary>
    public DbSet<HandledUpdate> HandledUpdates => Set<HandledUpdate>();

    /// <summary>What the LLM has cost, one line a month.</summary>
    public DbSet<MonthlySpending> LlmSpending => Set<MonthlySpending>();

    /// <summary>The app's fixed words in other languages.</summary>
    public DbSet<Translation> Translations => Set<Translation>();

    /// <summary>The owner's id in the housing service and their move-in rule: one row, once the owner is added.</summary>
    public DbSet<HousingOwner> HousingOwners => Set<HousingOwner>();

    /// <summary>Point the options at a PostgreSQL database with the naming rules of this repository.</summary>
    /// <param name="builder">The options builder.</param>
    /// <param name="connectionString">The PostgreSQL connection string.</param>
    public static void Configure(DbContextOptionsBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseNpgsql(connectionString).UseSnakeCaseNamingConvention();
    }

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<HandledUpdate>(update =>
        {
            update.ToTable("handled_updates");
            update.HasKey(item => new { item.Bot, item.UpdateId });
        });
        modelBuilder.Entity<MonthlySpending>(spending =>
        {
            spending.ToTable("llm_spending");
            spending.HasKey(item => item.Month);
        });
        modelBuilder.Entity<Translation>(translation =>
        {
            translation.ToTable("translations");
            translation.HasKey(item => new { item.Language, item.English });
        });
        modelBuilder.Entity<HousingOwner>(owner =>
        {
            owner.ToTable("housing_owners");
            owner.HasKey(item => item.Id);
            owner.Property(item => item.Id).ValueGeneratedNever();
        });
    }
}
