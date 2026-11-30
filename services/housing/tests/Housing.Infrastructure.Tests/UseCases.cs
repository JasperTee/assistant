namespace Housing.Infrastructure.Tests;

/// <summary>The three services wired to the PostgreSQL repositories over one new context, the way one request gets them.</summary>
internal sealed class UseCases : IAsyncDisposable
{
    private readonly HousingDbContext _db;

    public UseCases(PostgresFixture postgres)
    {
        _db = postgres.NewDb();
        var areas = new PostgresAreaRepository(_db);
        var rooms = new PostgresRoomRepository(_db);
        var people = new PostgresPersonRepository(_db);
        var documents = new PostgresDocumentRepository(_db);
        var auditLog = new PostgresAuditLog(_db);
        var unitOfWork = new PostgresUnitOfWork(_db);
        Rooms = new RoomService(areas, rooms, people, documents, auditLog, unitOfWork, TimeProvider.System);
        People = new PersonService(people, documents, auditLog, unitOfWork, TimeProvider.System);
        Invoices = new InvoiceService(areas, rooms, new PostgresInvoiceRepository(_db), auditLog, unitOfWork, TimeProvider.System);
    }

    public RoomService Rooms { get; }

    public PersonService People { get; }

    public InvoiceService Invoices { get; }

    public HousingDbContext Db => _db;

    public ValueTask DisposeAsync() => _db.DisposeAsync();
}
