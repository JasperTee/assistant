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
/// <param name="invoiceService">The small billing tasks.</param>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves the workflow's changes.</param>
/// <param name="time">The clock for audit lines.</param>
public sealed class BillingWorkflow(
    IAreaRepository areas,
    IRoomRepository rooms,
    IInvoiceRepository invoices,
    InvoiceService invoiceService,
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
        Area area = await FindAreaAsync(areas, ownerId, areaCode, cancellationToken);
        IReadOnlyList<Room> let = await rooms.FindLetAsync(area.Id, cancellationToken);
        List<WorkflowProblem> problems = new List<WorkflowProblem>();
        SortedDictionary<string, Invoice> drafts = new SortedDictionary<string, Invoice>(StringComparer.Ordinal);
        SortedDictionary<string, Invoice> issued = new SortedDictionary<string, Invoice>(StringComparer.Ordinal);
        HashSet<Guid> given = new HashSet<Guid>();
        foreach ((string roomCode, IReadOnlyList<BillLine> roomLines) in lines)
        {
            string where = $"{area.Code}{Codes.Separator}{roomCode.Trim().ToUpperInvariant()}";
            Room? room = await TryAsync(problems, where, () => FindRoomAsync(rooms, ownerId, where, cancellationToken));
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
            if (Find(room, InvoiceStatus.Issued, year, month) is { } done)
            {
                problems.Add(new WorkflowProblem(where, WorkflowException.PeriodIssued, $"{where} has invoice {done.Number} for {month}/{year}."));
                continue;
            }

            if (Find(room, InvoiceStatus.Draft, year, month) is not null)
            {
                problems.Add(new WorkflowProblem(where, WorkflowException.DraftExists, $"{where} already has a draft for {month}/{year}."));
                continue;
            }

            bool applied = true;
            foreach (BillLine line in roomLines)
            {
                applied &= Apply(problems, $"{where} {line.ChargeType.Trim().ToUpperInvariant()}", room, line, readOn);
            }

            Invoice? draft = applied
                ? await TryAsync(problems, where, () => invoiceService.CreateInvoiceAsync(room, year, month, movedInOn: null, cancellationToken))
                : null;
            if (draft is not null)
            {
                drafts[where] = draft;
            }
        }

        List<string> noData = new List<string>();
        foreach (Room room in let.Where(item => !given.Contains(item.Id)))
        {
            string where = $"{area.Code}{Codes.Separator}{room.Code}";
            await rooms.LoadForInvoiceAsync(room, cancellationToken);
            if (Find(room, InvoiceStatus.Draft, year, month) is { } earlier)
            {
                drafts[where] = earlier;
            }
            else if (Find(room, InvoiceStatus.Issued, year, month) is { } done)
            {
                issued[where] = done;
            }
            else
            {
                noData.Add(where);
            }
        }

        if (problems.Count > 0)
        {
            throw new WorkflowException(WorkflowException.NothingDone, problems);
        }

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
    /// <returns>The invoices issued, in room-code order.</returns>
    public async Task<IReadOnlyList<Invoice>> IssueAreaAsync(
        Guid ownerId, string areaCode, int year, int month, DateOnly issuedOn, CancellationToken cancellationToken)
    {
        Area area = await FindAreaAsync(areas, ownerId, areaCode, cancellationToken);
        IReadOnlyList<Invoice> drafts = await invoices.FindDraftsAsync(area.Id, year, month, cancellationToken);
        if (drafts.Count == 0)
        {
            return drafts;
        }

        int numbered = await invoices.CountNumberedAsync(ownerId, year, month, cancellationToken);
        foreach (Invoice draft in drafts)
        {
            InvoiceService.Issue(draft, ++numbered, issuedOn);
            Audit(ownerId, draft.RoomId);
        }

        await SaveAsync(cancellationToken);
        return drafts;
    }

    // the room's invoice of the period with this status; its invoices must be loaded
    private static Invoice? Find(Room room, InvoiceStatus status, int year, int month) =>
        room.Invoices.LastOrDefault(invoice => invoice.Status == status && invoice.Year == year && invoice.Month == month);

    // one line of a room: a new reading for a metered type, otherwise an amount on the tab; false when it broke a rule
    private static bool Apply(List<WorkflowProblem> problems, string where, Room room, BillLine line, DateOnly readOn)
    {
        try
        {
            ChargeType type = TypeOf(room.Area, line.ChargeType);
            if (type.Method != ChargeMethod.Metered)
            {
                RoomService.AddCharge(room, type.Code, line.Value, readOn, line.Note);
                return true;
            }

            if (line.Value is not { } value || value != decimal.Truncate(value) || value < 0 || value > int.MaxValue)
            {
                problems.Add(new WorkflowProblem(where, WorkflowException.ReadingNotWhole, $"{line.Value} is not a meter reading."));
                return false;
            }

            InvoiceService.RecordReading(room, type.Code, readOn, (int)value);
            return true;
        }
        catch (HousingException exception)
        {
            problems.Add(new WorkflowProblem(where, exception.Error, exception.Message));
            return false;
        }
    }

    // run one step; a broken rule becomes a problem and the workflow goes on to find the others
    private static async Task<T?> TryAsync<T>(List<WorkflowProblem> problems, string where, Func<Task<T>> step)
        where T : class
    {
        try
        {
            return await step();
        }
        catch (HousingException exception)
        {
            problems.Add(new WorkflowProblem(where, exception.Error, exception.Message));
            return null;
        }
    }
}
