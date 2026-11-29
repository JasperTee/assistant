namespace Housing.Application;

/// <summary>
/// The housing database as the use cases see it: one set per thing a command starts from. A command loads only what it needs
/// with LINQ, and EF Core links what it loads (a room's leases, an invoice's items) to the objects already loaded.
/// Infrastructure maps it to PostgreSQL and encrypts the personal fields (ADR-04, ADR-20).
/// </summary>
/// <param name="options">The options of the derived context.</param>
public abstract class HousingDb(DbContextOptions options) : DbContext(options)
{
    /// <summary>Every owner's rental areas.</summary>
    public DbSet<Area> Areas => Set<Area>();

    /// <summary>Every room.</summary>
    public DbSet<Room> Rooms => Set<Room>();

    /// <summary>Owners and tenants.</summary>
    public DbSet<Person> People => Set<Person>();

    /// <summary>Every document: ID cards, residence registrations, contact details and leases.</summary>
    public DbSet<Document> Documents => Set<Document>();

    /// <summary>Every area's fees.</summary>
    public DbSet<Fee> Fees => Set<Fee>();

    /// <summary>Every area's meters, in use or retired.</summary>
    public DbSet<Meter> Meters => Set<Meter>();

    /// <summary>Every invoice: drafts, issued and voided.</summary>
    public DbSet<Invoice> Invoices => Set<Invoice>();

    /// <summary>Every charge item, whatever its status (ADR-21).</summary>
    public DbSet<ChargeItem> ChargeItems => Set<ChargeItem>();
}
