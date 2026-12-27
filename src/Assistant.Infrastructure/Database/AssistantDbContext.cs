using System.Data;
using Assistant.Domain.Assistants.Context.Conversations;
using Assistant.Domain.Assistants.Context.Memories;
using Assistant.Domain.Execution.Schedules;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Assistant.Infrastructure.Database;

public sealed class AssistantDbContext(DbContextOptions<AssistantDbContext> options) : DbContext(options)
{
    // EF tooling only needs the model to generate migrations
    public AssistantDbContext() : this(new DbContextOptions<AssistantDbContext>()) { }

    internal sealed record AssistantRow(Guid Id, string Name, string Instructions);
    internal sealed record ToolRow(Guid AssistantId, string Operation);
    internal sealed record ConversationRow(Guid Id, Guid AssistantId);
    internal sealed record ScheduleRow(Guid Id, Guid AssistantId, ScheduleFrequency Frequency, int Interval,
        DateTimeOffset StartsAt, DateTimeOffset? EndsAt, DateTimeOffset NextRunAt, string TimeZone, ScheduleStatus Status);

    internal DbSet<AssistantRow> Assistants => Set<AssistantRow>();
    internal DbSet<ToolRow> Tools => Set<ToolRow>();
    internal DbSet<ConversationRow> Conversations => Set<ConversationRow>();
    internal DbSet<ScheduleRow> Schedules => Set<ScheduleRow>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.UseNpgsql(postgres => postgres.CommandTimeout(15)).UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        EntityTypeBuilder<AssistantRow> assistant = modelBuilder.Entity<AssistantRow>();
        assistant.ToTable("assistants", table => table.HasCheckConstraint("ck_llm_pair",
            "(provider IS NULL AND model IS NULL) OR (provider IS NOT NULL AND model IS NOT NULL AND btrim(provider) <> '' AND btrim(model) <> '')"));
        assistant.Property(a => a.Id).ValueGeneratedNever();
        assistant.Property<string?>("Provider");
        assistant.Property<string?>("Model");

        EntityTypeBuilder<ToolRow> tool = modelBuilder.Entity<ToolRow>();
        tool.ToTable("assistant_tools").HasKey(t => new { t.AssistantId, t.Operation });
        tool.HasOne<AssistantRow>().WithMany().HasForeignKey(t => t.AssistantId);

        EntityTypeBuilder<ConversationRow> conversation = modelBuilder.Entity<ConversationRow>();
        conversation.ToTable("conversations").Property(c => c.Id).ValueGeneratedNever();
        conversation.HasOne<AssistantRow>().WithMany().HasForeignKey(c => c.AssistantId);

        EntityTypeBuilder<MemoryItem> memory = Ordered<MemoryItem, AssistantRow>(modelBuilder, "memories", "AssistantId");
        memory.Property(m => m.Content);
        memory.Property(m => m.CreatedAt);

        EntityTypeBuilder<Message> message = Ordered<Message, ConversationRow>(modelBuilder, "messages", "ConversationId");
        message.Property(m => m.Actor).HasConversion<string>();
        message.Property(m => m.Content);
        message.Property(m => m.CreatedAt);

        EntityTypeBuilder<ScheduleRow> schedule = modelBuilder.Entity<ScheduleRow>();
        schedule.ToTable("schedules").Property(s => s.Id).ValueGeneratedNever();
        schedule.HasOne<AssistantRow>().WithMany().HasForeignKey(s => s.AssistantId);
        schedule.Property(s => s.Frequency).HasConversion<string>();
        schedule.Property(s => s.Status).HasConversion<string>();
        schedule.HasIndex(s => new { s.AssistantId, s.Status, s.NextRunAt });

        EntityTypeBuilder<ExecutionTask> task = Ordered<ExecutionTask, ScheduleRow>(modelBuilder, "execution_tasks", "ScheduleId");
        task.Property(t => t.Operation);
        task.Property(t => t.Arguments).HasColumnType("jsonb");
    }

    private static EntityTypeBuilder<T> Ordered<T, TParent>(ModelBuilder model, string table, string foreignKey)
        where T : class where TParent : class
    {
        EntityTypeBuilder<T> entity = model.Entity<T>();
        entity.ToTable(table).Property<Guid>("Id").ValueGeneratedNever();
        entity.Property<Guid>(foreignKey);
        entity.Property<int>("Position");
        entity.HasOne<TParent>().WithMany().HasForeignKey(foreignKey).OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(foreignKey, "Position").IsUnique();
        return entity;
    }

    // match PostgreSQL timestamp precision when comparing instants supplied by the caller
    internal static DateTimeOffset StoredInstant(DateTimeOffset instant) =>
        new DateTimeOffset(instant.UtcTicks - (instant.UtcTicks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);

    internal IOrderedQueryable<T> Children<T>(string key, Guid parentId) where T : class =>
        Set<T>().AsNoTracking().Where(item => EF.Property<Guid>(item, key) == parentId)
            .OrderBy(item => EF.Property<int>(item, "Position"));

    internal void Append<T>(string key, Guid parentId, IReadOnlyList<T> items, int start = 0) where T : class
    {
        for (int position = start; position < items.Count; position++)
        {
            Add(items[position]);
            Entry(items[position]).Property(key).CurrentValue = parentId;
            Entry(items[position]).Property("Position").CurrentValue = position;
        }
    }

    internal Task WriteAsync(Func<Task> write, CancellationToken cancellationToken) =>
        RunAsync(async () =>
        {
            await write();
            return true;
        }, true, cancellationToken);

    internal async Task<T> RunAsync<T>(Func<Task<T>> action, bool write, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            IsolationLevel isolation = write ? IsolationLevel.ReadCommitted : IsolationLevel.RepeatableRead;
            await using IDbContextTransaction transaction = await Database.BeginTransactionAsync(isolation, cancellationToken);
            T result = await action();
            if (write)
            {
                await SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (Exception error) when (error is NpgsqlException or DbUpdateException or TimeoutException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new InfrastructureException(InfrastructureException.DatabaseUnavailable);
        }
        finally
        {
            ChangeTracker.Clear();
        }
    }
}
