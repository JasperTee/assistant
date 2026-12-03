using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore.Design;

namespace Housing.Infrastructure.Database;

/// <summary>
/// Builds the context for "dotnet ef migrations add", which only reads the model: it never connects, so the connection string points
/// nowhere and the field key is a throwaway (encryption does not change a column's type).
/// </summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<HousingDbContext>
{
    /// <inheritdoc/>
    public HousingDbContext CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<HousingDbContext> builder = new DbContextOptionsBuilder<HousingDbContext>();
        HousingDbContext.Configure(builder, "Host=localhost;Database=housing");
        return new HousingDbContext(builder.Options, new FieldCipher(RandomNumberGenerator.GetBytes(32)));
    }
}
