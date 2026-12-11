namespace Housing.Application.Workflows;

/// <summary>
/// The questions the app asks the housing service, answered without changing anything (ADR-45). A workflow of the first tier
/// (ADR-42), as each question reads across rooms, people and invoices; it never saves and writes no audit line. Like the commands, every method
/// takes the owner's id and reaches areas, rooms and invoices by code or number; another owner's data is "not found". The answers
/// hold personal data (names, phone numbers, papers): the app keeps them away from the LLM (security rules). It reads through the
/// same repositories as the commands but is given no unit of work, so it can never save.
/// </summary>
/// <param name="areas">The owner's areas.</param>
/// <param name="rooms">The owner's rooms.</param>
/// <param name="invoices">The owner's invoices.</param>
/// <param name="people">Owners and tenants.</param>
/// <param name="documents">Documents, leases included.</param>
/// <param name="auditLog">The audit log, read only here.</param>
public sealed class QueryWorkflow(
    IAreaRepository areas,
    IRoomRepository rooms,
    IInvoiceRepository invoices,
    IPersonRepository people,
    IDocumentRepository documents,
    IAuditLog auditLog)
{
    /// <summary>"Which areas do I have?": the owner's areas in use with their charge types, ordered by code.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The areas.</returns>
    public Task<IReadOnlyList<Area>> ListAreasAsync(Guid ownerId, CancellationToken cancellationToken) =>
        areas.ListAsync(ownerId, cancellationToken);

    /// <summary>An area's charge types and prices, and its rooms in use: who lives there and which are let.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, such as "AT1".</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The area and its rooms.</returns>
    public async Task<AreaOverview> GetAreaAsync(Guid ownerId, string areaCode, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        IReadOnlyList<Room> inUse = await rooms.ListAsync(area.Id, cancellationToken);
        IReadOnlyList<Room> let = await rooms.FindLetAsync(area.Id, cancellationToken);
        return new AreaOverview(area, inUse, let.Select(room => room.Id).ToHashSet());
    }

    /// <summary>A room: its residents, lease in force, meters with their last readings, tab, drafts and issued invoices.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The room and its lease.</returns>
    public async Task<RoomOverview> GetRoomAsync(Guid ownerId, string roomCode, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        Document? last = await documents.FindLastLeaseAsync(room.Id, cancellationToken);
        return new RoomOverview(room, last is not null && ((Lease)last).IsActive ? (Lease)last : null);
    }

    /// <summary>An issued or voided invoice by its number: its lines, payments and note.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="number">The number, such as "2026-11-001".</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoice.</returns>
    public async Task<Invoice> GetInvoiceAsync(Guid ownerId, string number, CancellationToken cancellationToken)
    {
        return await invoices.GetAsync(ownerId, number, cancellationToken);
    }

    /// <summary>A room's draft for a period: its lines, for the owner to review.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P1".</param>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The draft.</returns>
    public async Task<Invoice> GetDraftAsync(Guid ownerId, string roomCode, int year, int month, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        await rooms.LoadTabAsync(room, cancellationToken);
        return room.DraftOf(year, month);
    }

    /// <summary>"Who still owes?": issued invoices with something left to pay (either way), oldest period first.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">An area's code, or null for every area.</param>
    /// <param name="overdueOn">To list only the invoices late on this day (their due day is before it); null for all.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The invoices with their rooms.</returns>
    public async Task<IReadOnlyList<RoomInvoice>> ListUnpaidAsync(
        Guid ownerId, string? areaCode, DateOnly? overdueOn, CancellationToken cancellationToken)
    {
        Guid? areaId = null;
        if (areaCode is not null)
        {
            areaId = (await areas.GetAsync(ownerId, areaCode, cancellationToken)).Id;
        }

        IReadOnlyList<Invoice> unpaid = await invoices.ListUnpaidAsync(ownerId, areaId, overdueOn, cancellationToken);
        IReadOnlyDictionary<Guid, string> codes = await rooms.CodesAsync(ownerId, unpaid.Select(invoice => invoice.RoomId).ToList(), cancellationToken);
        return unpaid
            .OrderBy(invoice => invoice.Year).ThenBy(invoice => invoice.Month).ThenBy(invoice => invoice.Number, StringComparer.Ordinal)
            .Select(invoice => new RoomInvoice(codes[invoice.RoomId], invoice))
            .ToList();
    }

    /// <summary>
    /// "What runs out soon?": leases in force whose contract ends, residence registrations and ID cards of the owner's tenants that
    /// expire between two days, soonest first.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="from">The first day, such as today.</param>
    /// <param name="to">The last day, such as 30 days from today.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The papers with their holders.</returns>
    public async Task<IReadOnlyList<ExpiringPaper>> ListExpiringAsync(Guid ownerId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        IReadOnlyList<Tenant> tenants = await people.ListTenantsAsync(ownerId, cancellationToken);
        List<Guid> leaseRooms = tenants.SelectMany(tenant => tenant.Documents).OfType<Lease>()
            .Where(lease => lease.IsActive && lease.RoomId is not null).Select(lease => lease.RoomId!.Value).ToList();
        IReadOnlyDictionary<Guid, string> codes = await rooms.CodesAsync(ownerId, leaseRooms, cancellationToken);
        List<ExpiringPaper> papers = new List<ExpiringPaper>();
        foreach (Document paper in tenants.SelectMany(tenant => tenant.Documents).DistinctBy(document => document.Id))
        {
            DateOnly? expiresOn = paper switch
            {
                Lease lease when lease.IsActive => lease.ContractEndOn,
                ResidenceRegistration registration => registration.ExpiresOn,
                IdentityCard card => card.ExpiresOn,
                _ => null,
            };
            if (expiresOn is not { } day || day < from || day > to)
            {
                continue;
            }

            List<Tenant> holders = tenants.Where(tenant => tenant.Documents.Any(document => document.Id == paper.Id)).ToList();
            string? roomCode = paper is Lease { RoomId: { } roomId } ? codes.GetValueOrDefault(roomId) : null;
            papers.Add(new ExpiringPaper(paper, day, holders, roomCode));
        }

        return papers.OrderBy(paper => paper.ExpiresOn).ToList();
    }

    /// <summary>The owner's tenants with their papers and the room each lives in, optionally only those living in one area.</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">An area's code, or null for every tenant, those living nowhere included.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The tenants, ordered by room code then name.</returns>
    public async Task<IReadOnlyList<TenantLine>> ListTenantsAsync(Guid ownerId, string? areaCode, CancellationToken cancellationToken)
    {
        string? prefix = areaCode is null ? null : $"{Codes.Check(areaCode)}{Codes.Separator}";
        IReadOnlyList<Tenant> tenants = await people.ListTenantsAsync(ownerId, cancellationToken);
        List<Guid> homes = tenants.Where(tenant => tenant.RoomId is not null).Select(tenant => tenant.RoomId!.Value).ToList();
        IReadOnlyDictionary<Guid, string> codes = await rooms.CodesAsync(ownerId, homes, cancellationToken);
        return Lines(tenants, codes).Where(line => prefix is null || (line.RoomCode?.StartsWith(prefix, StringComparison.Ordinal) ?? false)).ToList();
    }

    /// <summary>"Show me the whole database": all the service keeps for the owner, whatever its status, for the workbook (ADR-59).</summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Everything.</returns>
    /// <exception cref="PersonException">There is no such owner (<see cref="PersonException.PersonNotFound"/>).</exception>
    public async Task<Everything> GetEverythingAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        IReadOnlyList<Person> everyone = await people.ListAsync(ownerId, cancellationToken);
        Owner owner = everyone.OfType<Owner>().SingleOrDefault() ?? throw new PersonException(PersonException.PersonNotFound);
        IReadOnlyList<Area> allAreas = await areas.ListAllAsync(ownerId, cancellationToken);
        IReadOnlyList<Room> allRooms = await rooms.ListAllAsync(ownerId, cancellationToken);
        Dictionary<Guid, string> codes = allRooms.ToDictionary(room => room.Id, room => $"{room.Area.Code}{Codes.Separator}{room.Code}");
        IReadOnlyList<AuditEntry> history = await auditLog.ListAsync(ownerId, cancellationToken);
        return new Everything(owner, allAreas, allRooms, Lines(everyone.OfType<Tenant>(), codes).ToList(), history);
    }

    private static IEnumerable<TenantLine> Lines(IEnumerable<Tenant> tenants, IReadOnlyDictionary<Guid, string> codes) =>
        tenants
            .Select(tenant => new TenantLine(tenant, tenant.RoomId is { } roomId ? codes.GetValueOrDefault(roomId) : null))
            .OrderBy(line => line.RoomCode ?? "~", StringComparer.Ordinal)
            .ThenBy(line => line.Tenant.LastName, StringComparer.CurrentCulture)
            .ThenBy(line => line.Tenant.FirstName, StringComparer.CurrentCulture);
}
