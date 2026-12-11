using Microsoft.EntityFrameworkCore.Design;

namespace TelegramApp.Infrastructure.Database;

/// <summary>Builds the context for "dotnet ef migrations add", which only reads the model: it never connects, so the connection string points nowhere.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<TelegramDbContext>
{
    /// <inheritdoc/>
    public TelegramDbContext CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<TelegramDbContext> builder = new DbContextOptionsBuilder<TelegramDbContext>();
        TelegramDbContext.Configure(builder, "Host=localhost;Database=telegram");
        return new TelegramDbContext(builder.Options);
    }
}
