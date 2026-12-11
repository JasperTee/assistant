namespace Housing.Application.Workflows;

/// <summary>
/// The first tier of use cases (ADR-42): one call does what the owner asks for a whole area, the way they say it ("bill AT1 for
/// November, here are the readings"), by running the small tasks of the second tier (<see cref="InvoiceService"/>,
/// <see cref="RoomService"/>) room by room. Every step is checked first: if any of them breaks a rule, nothing is saved and every
/// problem is reported at once (<see cref="WorkflowException"/>). Otherwise the changes are saved together, with one audit line
/// per room changed.
/// </summary>
/// <param name="areas">The owner's areas.</param>
/// <param name="rooms">The owner's rooms.</param>
/// <param name="invoices">The owner's invoices.</param>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves the workflow's changes.</param>
/// <param name="time">The clock for audit lines.</param>
public sealed class BillingWorkflow(
    IAreaRepository areas,
    IRoomRepository rooms,
    IInvoiceRepository invoices,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    TimeProvider time) : HousingService(auditLog, unitOfWork, time)
{
    /// <summary>
    /// Bill an area for one period from the data given (ADR-26, ADR-42). Each room given must have a lease in force (403) and no
    /// invoice for the period yet, neither a draft (404) nor an issued one (405); its readings are recorded, its amounts put on its tab,
    /// then its draft is made. Readings not given must have been recorded before (325); a room with no meter is given with no lines.
    /// Every other room with a lease in force is reported as it stands: its draft made earlier, its invoice already issued, or no data
    /// yet, which is not an error.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, such as "AT1".</param>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in, 1 to 12.</param>
    /// <param name="readOn">The day the meters were read and the amounts added.</param>
    /// <param name="lines">By room code inside the area, such as "P1": its readings and amounts, such as ELEC 1950, REPAIR 120000.</param>
    /// <param name="cancellationToken">Stops the workflow.</param>
    /// <returns>Where every room with a lease in force stands.</returns>
    /// <exception cref="WorkflowException">A step broke a rule; nothing was saved (<see cref="WorkflowException.NothingDone"/>).</exception>
    public async Task<AreaBill> BillAreaAsync(
        Guid ownerId,
        string areaCode,
        int year,
        int month,
        DateOnly readOn,
        IReadOnlyDictionary<string, IReadOnlyList<BillLine>> lines,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        IReadOnlyList<Room> let = await rooms.FindLetAsync(area.Id, cancellationToken);
        List<WorkflowProblem> problems = new List<WorkflowProblem>();
        SortedDictionary<string, Invoice> drafts = new SortedDictionary<string, Invoice>(StringComparer.Ordinal);
        SortedDictionary<string, Invoice> issued = new SortedDictionary<string, Invoice>(StringComparer.Ordinal);
        HashSet<Guid> given = new HashSet<Guid>();
        Dictionary<string, Room> ready = new Dictionary<string, Room>();
        foreach ((string roomCode, IReadOnlyList<BillLine> roomLines) in lines)
        {
            string where = $"{area.Code}{Codes.Separator}{roomCode.Trim().ToUpperInvariant()}";
            Room? room = await WorkflowSteps.TryAsync(problems, where, () => rooms.GetAsync(ownerId, where, cancellationToken));
            if (room is null)
            {
                continue;
            }

            given.Add(room.Id);
            if (!let.Any(item => item.Id == room.Id))
            {
                problems.Add(new WorkflowProblem(where, WorkflowException.RoomNotLet, $"{where} has no lease in force."));
                continue;
            }

            await rooms.LoadForInvoiceAsync(room, cancellationToken);
            if (WorkflowSteps.Find(room, InvoiceStatus.Issued, year, month) is { } done)
            {
                problems.Add(new WorkflowProblem(where, WorkflowException.PeriodIssued, $"{where} has invoice {done.Number} for {month}/{year}."));
                continue;
            }

            if (WorkflowSteps.Find(room, InvoiceStatus.Draft, year, month) is not null)
            {
                problems.Add(new WorkflowProblem(where, WorkflowException.DraftExists, $"{where} already has a draft for {month}/{year}."));
                continue;
            }

            if (WorkflowSteps.ApplyAll(problems, where, room, roomLines, readOn))
            {
                ready[where] = room;
            }
        }

        // the drafts come after every reading: a room's bill takes off the meters behind its own, which are other rooms' (ADR-61); the
        // rooms were loaded for the checks above, so the drafts are made from what is in memory
        foreach ((string where, Room room) in ready)
        {
            if (WorkflowSteps.Try(problems, where, () => room.CreateInvoice(year, month)) is { } draft)
            {
                drafts[where] = draft;
            }
        }

        List<string> noData = new List<string>();
        foreach (Room room in let.Where(item => !given.Contains(item.Id)))
        {
            string where = $"{area.Code}{Codes.Separator}{room.Code}";
            await rooms.LoadForInvoiceAsync(room, cancellationToken);
            if (WorkflowSteps.Find(room, InvoiceStatus.Draft, year, month) is { } earlier)
            {
                drafts[where] = earlier;
            }
            else if (WorkflowSteps.Find(room, InvoiceStatus.Issued, year, month) is { } done)
            {
                issued[where] = done;
            }
            else
            {
                noData.Add(where);
            }
        }

        WorkflowSteps.ThrowIfAny(problems);

        foreach (Room room in let.Where(item => given.Contains(item.Id)))
        {
            Audit(ownerId, room.Id);
        }

        await SaveAsync(cancellationToken);
        return new AreaBill(drafts, issued, noData);
    }

    /// <summary>
    /// Issue every draft of an area's rooms for one period, numbered one after another in room-code order, such as "2026-12-001",
    /// "2026-12-002" (ADR-42). Nothing to issue changes nothing.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="areaCode">The area's code, such as "AT1".</param>
    /// <param name="year">The year the period starts in.</param>
    /// <param name="month">The month the period starts in, 1 to 12.</param>
    /// <param name="issuedOn">The day they are issued.</param>
    /// <param name="cancellationToken">Stops the workflow.</param>
    /// <returns>The invoices issued with their rooms' full codes, in room-code order.</returns>
    public async Task<IReadOnlyList<RoomInvoice>> IssueAreaAsync(
        Guid ownerId, string areaCode, int year, int month, DateOnly issuedOn, CancellationToken cancellationToken)
    {
        Area area = await areas.GetAsync(ownerId, areaCode, cancellationToken);
        IReadOnlyList<Invoice> drafts = await invoices.FindDraftsAsync(area.Id, year, month, cancellationToken);
        if (drafts.Count == 0)
        {
            return [];
        }

        IReadOnlyDictionary<Guid, string> codes = await rooms.CodesAsync(ownerId, drafts.Select(draft => draft.RoomId).ToList(), cancellationToken);
        int numbered = await invoices.CountNumberedAsync(ownerId, year, month, cancellationToken);
        foreach (Invoice draft in drafts)
        {
            InvoiceService.Issue(draft, ++numbered, issuedOn);
            Audit(ownerId, draft.RoomId);
        }

        await SaveAsync(cancellationToken);
        return drafts.Select(draft => new RoomInvoice(codes[draft.RoomId], draft)).ToList();
    }
}
