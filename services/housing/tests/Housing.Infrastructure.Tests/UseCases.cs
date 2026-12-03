namespace Housing.Infrastructure.Tests;

/// <summary>The services and the workflow wired to the PostgreSQL repositories over one new context, the way one request gets them.</summary>
internal sealed class UseCases : IAsyncDisposable
{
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
        Rooms = new RoomService(areas, rooms, people, documents, auditLog, unitOfWork, TimeProvider.System);
        PostgresInvoiceRepository invoices = new PostgresInvoiceRepository(_db);
        People = new PersonService(people, documents, auditLog, unitOfWork, TimeProvider.System);
        Invoices = new InvoiceService(areas, rooms, invoices, auditLog, unitOfWork, TimeProvider.System);
        Billing = new BillingWorkflow(areas, rooms, invoices, Invoices, auditLog, unitOfWork, TimeProvider.System);
        Tenancy = new TenancyWorkflow(rooms, people, documents, invoices, Rooms, Invoices, auditLog, unitOfWork, TimeProvider.System);
        Queries = new QueryWorkflow(areas, rooms, invoices, people, documents);
        Retention = new RetentionWorkflow(areas, rooms, invoices, people, documents, auditLog, unitOfWork, TimeProvider.System);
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
}
