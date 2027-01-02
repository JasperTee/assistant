namespace Housing.Infrastructure.Tests;

/// <summary>The services and the workflow wired to the PostgreSQL repositories over one new context, the way one request gets them.</summary>
internal sealed class UseCases : IAsyncDisposable
{
    // the tests' dates are fixed, so what the audit log records must be too
    private static readonly TimeProvider Clock = new FixedClock(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));
    private readonly HousingDbContext _db;

    public UseCases(PostgresFixture postgres)
    {
        _db = postgres.NewDb();
        PostgresAreaRepository areas = new PostgresAreaRepository(_db);
        PostgresRoomRepository rooms = new PostgresRoomRepository(_db);
        PostgresPersonRepository people = new PostgresPersonRepository(_db);
        PostgresDocumentRepository documents = new PostgresDocumentRepository(_db);
        PostgresAuditLog auditLog = new PostgresAuditLog(_db);
        PostgresUnitOfWork unitOfWork = new PostgresUnitOfWork(_db);
        Rooms = new RoomService(areas, rooms, people, documents, auditLog, unitOfWork, Clock);
        PostgresInvoiceRepository invoices = new PostgresInvoiceRepository(_db);
        People = new PersonService(people, documents, auditLog, unitOfWork, Clock);
        Invoices = new InvoiceService(areas, rooms, invoices, auditLog, unitOfWork, Clock);
        Billing = new BillingWorkflow(areas, rooms, invoices, auditLog, unitOfWork, Clock);
        Tenancy = new TenancyWorkflow(rooms, people, documents, invoices, Rooms, auditLog, unitOfWork, Clock);
        Queries = new QueryWorkflow(areas, rooms, invoices, people, documents, auditLog);
        Retention = new RetentionWorkflow(areas, rooms, invoices, people, documents, auditLog, unitOfWork, Clock);
    }

    public RoomService Rooms { get; }

    public PersonService People { get; }

    public InvoiceService Invoices { get; }

    public BillingWorkflow Billing { get; }

    public RetentionWorkflow Retention { get; }

    public TenancyWorkflow Tenancy { get; }

    public QueryWorkflow Queries { get; }

    public HousingDbContext Db => _db;

    public ValueTask DisposeAsync() => _db.DisposeAsync();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
