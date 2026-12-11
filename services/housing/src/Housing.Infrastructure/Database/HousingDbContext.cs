using System.Reflection;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Housing.Infrastructure.Database;

/// <summary>
/// The one housing database, in PostgreSQL (ADR-04, ADR-23): snake_case tables and columns, enums as text, codes stored in
/// capitals and unique among the things in use (ADR-41), personal fields encrypted with <see cref="FieldCipher"/>, documents one table per kind (TPT).
/// Business data is never deleted by a cascade: a row that others depend on cannot be deleted; only pieces that mean nothing alone
/// (readings, file copies, a replaced draft's lines) go with their parent (ADR-25).
/// Only Infrastructure sees it; the Application ring reaches the data through its own ports.
/// </summary>
/// <param name="options">Options made with <see cref="Configure"/>.</param>
/// <param name="cipher">The cipher for personal fields.</param>
public sealed class HousingDbContext(DbContextOptions<HousingDbContext> options, FieldCipher cipher) : DbContext(options)
{
    /// <summary>Every owner's rental areas.</summary>
    public DbSet<Area> Areas => Set<Area>();

    /// <summary>Every room.</summary>
    public DbSet<Room> Rooms => Set<Room>();

    /// <summary>Owners and tenants.</summary>
    public DbSet<Person> People => Set<Person>();

    /// <summary>Every document: ID cards, residence registrations, contact details and leases.</summary>
    public DbSet<Document> Documents => Set<Document>();

    /// <summary>Every area's charge types.</summary>
    public DbSet<ChargeType> ChargeTypes => Set<ChargeType>();

    /// <summary>Every room's meters, in use or retired.</summary>
    public DbSet<Meter> Meters => Set<Meter>();

    /// <summary>Every invoice: drafts, issued and voided.</summary>
    public DbSet<Invoice> Invoices => Set<Invoice>();

    /// <summary>Every charge item, whatever its status (ADR-21).</summary>
    public DbSet<Charge> Charges => Set<Charge>();

    /// <summary>The audit log: one line per command that changed data.</summary>
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    /// <summary>Point the options at a PostgreSQL database with the naming rules of this service.</summary>
    /// <param name="builder">The options builder.</param>
    /// <param name="connectionString">The PostgreSQL connection string.</param>
    public static void Configure(DbContextOptionsBuilder builder, string connectionString)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.UseNpgsql(connectionString, npgsql => npgsql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)).UseSnakeCaseNamingConvention();
    }

    /// <inheritdoc/>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        FillInvoiceOwners();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <inheritdoc/>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        FillInvoiceOwners();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <inheritdoc/>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
    }

    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        MapGetOnlyProperties(modelBuilder);
        MapAreas(modelBuilder);
        MapPeople(modelBuilder);
        MapDocuments(modelBuilder);
        MapInvoices(modelBuilder);
        modelBuilder.Entity<AuditEntry>(entry =>
        {
            entry.ToTable("audit_entries");
            entry.Property(item => item.Id).ValueGeneratedNever();
            entry.HasIndex(item => new { item.OwnerId, item.At });
        });
    }

    // EF Core maps only properties with a setter by itself; the domain's get-only values (Id, Name, Amount...) are stored too,
    // before any key or relationship is set up. Objects (the lease parties, the meter segments) are mapped one by one below.
    private static void MapGetOnlyProperties(ModelBuilder model)
    {
        Type[] entities = [typeof(Area), typeof(Room), typeof(Person), typeof(Owner), typeof(Tenant), typeof(Document),
            typeof(IdentityCard), typeof(ResidenceRegistration), typeof(ContactDetail), typeof(Lease), typeof(DocumentFile),
            typeof(ChargeType), typeof(Meter), typeof(Invoice), typeof(Charge)];
        foreach (Type type in entities)
        {
            EntityTypeBuilder entity = model.Entity(type);
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                bool isValue = property.PropertyType.IsValueType || property.PropertyType == typeof(string);
                bool isAutoProperty = type.GetField($"<{property.Name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance) is not null;
                if (property.SetMethod is null && isValue && isAutoProperty)
                {
                    entity.Property(property.PropertyType, property.Name);
                }
            }

            // ids are made by the domain (Guid v7), never by the database
            if (type.GetProperty("Id", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly) is not null)
            {
                entity.Property("Id").ValueGeneratedNever();
            }
        }
    }

    private static void MapAreas(ModelBuilder model)
    {
        model.Entity<Area>(area =>
        {
            area.ToTable("areas");
            // codes are stored in capitals; one area in use per code and owner, a removed area's code is free again (ADR-41)
            area.HasIndex(item => new { item.OwnerId, item.Code }).IsUnique().HasFilter("removed_on IS NULL");
            area.HasOne<Owner>().WithMany().HasForeignKey(item => item.OwnerId).OnDelete(DeleteBehavior.Restrict);
            area.HasMany(item => item.Rooms).WithOne("_area").HasForeignKey("AreaId").IsRequired().OnDelete(DeleteBehavior.Restrict);
            // a charge type the area removes is deleted by EF Core (ADR-39); the database itself never deletes one on its own
            area.HasMany(item => item.ChargeTypes).WithOne().HasForeignKey("AreaId").IsRequired().OnDelete(DeleteBehavior.ClientCascade);
        });

        model.Entity<Room>(room =>
        {
            room.ToTable("rooms");
            room.HasIndex("AreaId", nameof(Room.Code)).IsUnique().HasFilter("removed_on IS NULL");
            // a removed room's meters go with it (ADR-37): EF Core deletes the meters a command took off a room, with their readings;
            // the database itself never deletes them on its own
            room.HasMany(item => item.Meters).WithOne().HasForeignKey("RoomId").IsRequired().OnDelete(DeleteBehavior.ClientCascade);
            room.Property<Dictionary<Guid, decimal>>("_prices").HasColumnName("prices")
                .HasConversion(StoredValues.AmountsByType, StoredValues.AmountsByTypeComparer);
            room.HasMany(item => item.Residents).WithOne().HasForeignKey(tenant => tenant.RoomId);
            room.HasMany<Charge>("_charges").WithOne().HasForeignKey("RoomId");
            // EF Core deletes a replaced draft it has loaded; the database itself refuses to delete a room's invoices
            room.HasMany(item => item.Invoices).WithOne().HasForeignKey(invoice => invoice.RoomId).IsRequired()
                .OnDelete(DeleteBehavior.ClientCascade);
            room.Ignore(item => item.Area);
            room.Ignore(item => item.Tab);
            room.Ignore(item => item.Cancelled);
            room.Ignore(item => item.Prices);
        });
    }

    private void MapPeople(ModelBuilder model)
    {
        model.Entity<Person>(person =>
        {
            person.ToTable("people");
            person.HasDiscriminator<string>("kind").HasValue<Owner>("owner").HasValue<Tenant>("tenant");
            person.Property(item => item.LastName).HasConversion(cipher.Text);
            person.Property(item => item.FirstName).HasConversion(cipher.Text);

            // the owner a person belongs to: a tenant's owner, or an owner's own id; every query filters on it
            person.Property<Guid>("OwnerId");
            person.HasOne<Owner>().WithMany().HasForeignKey("OwnerId").OnDelete(DeleteBehavior.Restrict);
            person.HasMany(item => item.Documents).WithMany("_holders").UsingEntity(
                "person_documents",
                document => document.HasOne(typeof(Document)).WithMany().HasForeignKey("DocumentId"),
                holder => holder.HasOne(typeof(Person)).WithMany().HasForeignKey("PersonId").OnDelete(DeleteBehavior.Restrict));
        });
    }

    private void MapDocuments(ModelBuilder model)
    {
        model.Entity<Document>(document =>
        {
            document.ToTable("documents");
            document.UseTptMappingStrategy();
            document.HasMany(item => item.Files).WithOne().HasForeignKey("DocumentId").IsRequired();
            document.Ignore(item => item.HolderIds);
        });

        model.Entity<DocumentFile>(file =>
        {
            file.ToTable("document_files");
            file.OwnsMany(item => item.Locations, location =>
            {
                location.ToTable("file_locations");
                location.WithOwner().HasForeignKey("DocumentFileId");
            });
        });

        model.Entity<IdentityCard>(card =>
        {
            card.ToTable("identity_cards");
            foreach (string? name in new[] { nameof(IdentityCard.Number), nameof(IdentityCard.LastName), nameof(IdentityCard.FirstName), nameof(IdentityCard.Sex),
                nameof(IdentityCard.Nationality), nameof(IdentityCard.PlaceOfOrigin), nameof(IdentityCard.PlaceOfResidence) })
            {
                card.Property<string>(name).HasConversion(cipher.Text);
            }

            card.Property(item => item.BirthDate).HasConversion(cipher.Date);
            card.Property(item => item.IssuedOn).HasConversion(cipher.Date);
            card.Property(item => item.ExpiresOn).HasConversion(cipher.Date);
        });

        // the dates stay readable for "expires soon" lists; who registered and when it was confirmed are not personal
        model.Entity<ResidenceRegistration>(registration =>
        {
            registration.ToTable("residence_registrations");
            registration.Property(item => item.LastName).HasConversion(cipher.Text);
            registration.Property(item => item.FirstName).HasConversion(cipher.Text);
            registration.Property(item => item.IdentityNumber).HasConversion(cipher.Text);
            registration.Property(item => item.BirthDate).HasConversion(cipher.Date);
            registration.Property(item => item.Address).HasConversion(cipher.Text);
        });

        model.Entity<ContactDetail>(contact =>
        {
            contact.ToTable("contact_details");
            contact.Property(item => item.Value).HasConversion(cipher.Text);
        });

        model.Entity<Lease>(lease =>
        {
            lease.ToTable("leases");
            lease.HasOne<Room>().WithMany().HasForeignKey(item => item.RoomId);

            // a room has one lease in force at a time; the Application ring checks it first, the database refuses the rest (ADR-32)
            lease.HasIndex(item => item.RoomId).IsUnique().HasFilter("ended_on IS NULL");
            // the parties are values in the lease's row, not rows of their own
            lease.ComplexProperty(item => item.Owner, MapParty);
            lease.ComplexProperty(item => item.Tenant, MapParty);
        });
    }

    private void MapParty(ComplexPropertyBuilder<LeaseParty> party)
    {
        party.Property(item => item.LastName).HasConversion(cipher.Text);
        party.Property(item => item.FirstName).HasConversion(cipher.Text);
        party.Property(item => item.IdentityNumber).HasConversion(cipher.Text);
        party.Property(item => item.Phone).HasConversion(cipher.Text);
        party.Property(item => item.Address).HasConversion(cipher.Text);
        party.Property(item => item.BirthDate).HasConversion(cipher.Date);
    }

    private static void MapInvoices(ModelBuilder model)
    {
        model.Entity<ChargeType>(type =>
        {
            type.ToTable("charge_types");
            type.HasIndex("AreaId", nameof(ChargeType.Code)).IsUnique();
            type.PrimitiveCollection(item => item.RoomKinds).HasField("_roomKinds").ElementType(kind => kind.HasConversion<string>());
        });

        model.Entity<Meter>(meter =>
        {
            meter.ToTable("meters");
            meter.HasOne<ChargeType>().WithMany().HasForeignKey(item => item.ChargeTypeId).OnDelete(DeleteBehavior.Restrict);
            // the room whose meter counts this one too (ADR-61); deleting that room two years after it was removed only clears the link
            meter.HasOne<Room>().WithMany().HasForeignKey(item => item.BehindRoomId).OnDelete(DeleteBehavior.SetNull);
            meter.OwnsMany(item => item.Readings, reading =>
            {
                reading.ToTable("meter_readings");
                reading.WithOwner().HasForeignKey("MeterId");
            });
        });

        model.Entity<Invoice>(invoice =>
        {
            invoice.ToTable("invoices");
            invoice.Property<int>("_dueDays").HasColumnName("due_days");
            // the owner, filled in when the invoice is first saved: numbers are counted per owner (ADR-24), and this index makes sure
            // two of an owner's invoices never share one (ADR-50)
            invoice.Property<Guid>("OwnerId");
            invoice.HasOne<Owner>().WithMany().HasForeignKey("OwnerId").OnDelete(DeleteBehavior.Restrict);
            invoice.HasIndex("OwnerId", nameof(Invoice.Number)).IsUnique().HasFilter("number IS NOT NULL");
            invoice.HasMany(item => item.Items).WithOne().HasForeignKey(item => item.InvoiceId).OnDelete(DeleteBehavior.Cascade);
            invoice.OwnsMany(item => item.Payments, payment =>
            {
                payment.ToTable("payments");
                payment.WithOwner().HasForeignKey("InvoiceId");
                payment.HasKey(item => item.Id);
                payment.Property(item => item.Id).ValueGeneratedNever();
            });
        });

        model.Entity<Charge>(item =>
        {
            item.ToTable("charges");
            // no foreign key to charge_types: an issued or cancelled charge keeps its type's id and name after the type is removed (ADR-39)
            item.HasIndex(charge => charge.ChargeTypeId);
            item.Property(charge => charge.MeterSegments).HasConversion(StoredValues.MeterSegments!, StoredValues.MeterSegmentsComparer!);
        });
    }

    // a new invoice is made by its room (room.CreateInvoice), which the command has loaded with its area
    private void FillInvoiceOwners()
    {
        foreach (EntityEntry<Invoice> entry in ChangeTracker.Entries<Invoice>().Where(entry => entry.State == EntityState.Added))
        {
            Room room = Rooms.Local.First(room => room.Id == entry.Entity.RoomId);
            entry.Property("OwnerId").CurrentValue = room.Area.OwnerId;
        }
    }
}
