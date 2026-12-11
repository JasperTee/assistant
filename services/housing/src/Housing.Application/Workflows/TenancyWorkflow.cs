namespace Housing.Application.Workflows;

/// <summary>
/// Taking tenants in and seeing them out, each in the order that keeps the money right (ADR-44), built from the small tasks' steps
/// like every workflow (ADR-42): every step is checked first, nothing is saved if one breaks a rule, and every problem is reported.
/// </summary>
/// <param name="rooms">The owner's rooms.</param>
/// <param name="people">Owners and tenants.</param>
/// <param name="documents">Documents, leases included.</param>
/// <param name="invoices">The owner's invoices.</param>
/// <param name="roomService">The small room tasks.</param>
/// <param name="auditLog">The audit log.</param>
/// <param name="unitOfWork">Saves the workflow's changes.</param>
/// <param name="time">The clock for audit lines.</param>
public sealed class TenancyWorkflow(
    IRoomRepository rooms,
    IPersonRepository people,
    IDocumentRepository documents,
    IInvoiceRepository invoices,
    RoomService roomService,
    IAuditLog auditLog,
    IUnitOfWork unitOfWork,
    TimeProvider time) : HousingService(auditLog, unitOfWork, time)
{
    /// <summary>
    /// Take tenants into a room on the day they move in (ADR-44): add the new tenants with their phone and ID card, sign the lease
    /// (the room's rent and deposit become the lease's), record every meter on that day, put the lease's deposit and the owner's
    /// other amounts (such as PAPERWORK) on the tab, move everyone on the lease in, and make the move-in draft: rent and per-person
    /// charges from that day to the end of the period, the deposit and the amounts.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P2".</param>
    /// <param name="movedInOn">The day they move in.</param>
    /// <param name="tenantIds">Tenants the owner already has, each with a phone; may be empty.</param>
    /// <param name="newcomers">New tenants; may be empty, but someone must be on the lease.</param>
    /// <param name="lease">The contract, copied from the paper.</param>
    /// <param name="lines">Every meter's reading on the move-in day, such as ELEC 1200, and the owner's amounts, such as PAPERWORK 200000.</param>
    /// <param name="cancellationToken">Stops the workflow.</param>
    /// <returns>The lease, the tenants and the move-in draft.</returns>
    /// <exception cref="WorkflowException">A step broke a rule; nothing was saved.</exception>
    public async Task<TakenIn> TakeInTenantAsync(
        Guid ownerId,
        string roomCode,
        DateOnly movedInOn,
        IReadOnlyList<Guid> tenantIds,
        IReadOnlyList<Newcomer> newcomers,
        Lease lease,
        IReadOnlyList<BillLine> lines,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenantIds);
        ArgumentNullException.ThrowIfNull(newcomers);
        ArgumentNullException.ThrowIfNull(lease);
        ArgumentNullException.ThrowIfNull(lines);
        Person owner = await people.FindOwnerAsync(ownerId, cancellationToken) ?? throw new PersonException(PersonException.PersonNotFound);
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        string where = WorkflowSteps.CodeOf(room);
        List<WorkflowProblem> problems = new List<WorkflowProblem>();

        // who is on the lease
        List<Tenant> tenants = new List<Tenant>();
        List<Tenant> added = new List<Tenant>();
        foreach (Guid tenantId in tenantIds.Distinct())
        {
            Person? tenant = await people.FindTenantAsync(ownerId, tenantId, cancellationToken);
            if (tenant is null)
            {
                problems.Add(new WorkflowProblem($"tenant {tenantId}", PersonException.PersonNotFound, PersonException.PersonNotFound.Explanation));
                continue;
            }

            tenants.Add((Tenant)tenant);
        }

        foreach (Newcomer newcomer in newcomers)
        {
            WorkflowSteps.Try(problems, $"{newcomer.LastName} {newcomer.FirstName}", () =>
            {
                Person tenant = new Tenant(Guid.CreateVersion7(), newcomer.LastName, newcomer.FirstName);
                tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), ContactKind.Phone, newcomer.Phone));
                if (newcomer.IdentityCard is not null)
                {
                    tenant.AddDocument(newcomer.IdentityCard);
                }

                tenants.Add((Tenant)tenant);
                added.Add((Tenant)tenant);
            });
        }

        WorkflowSteps.ThrowIfAny(problems);

        // the lease, then the readings and the money of the move-in day
        await WorkflowSteps.TryAsync(problems, where, () => roomService.SignLeaseAsync((Owner)owner, room, tenants, lease, cancellationToken));
        WorkflowSteps.ThrowIfAny(problems);
        WorkflowSteps.ApplyAll(problems, where, room, lines, movedInOn);
        if (lease.Deposit > 0)
        {
            WorkflowSteps.Try(problems, $"{where} DEPOSIT", () => RoomService.AddCharge(room, Area.DepositCode, amount: null, movedInOn, note: null));
        }

        WorkflowSteps.ThrowIfAny(problems);

        // everyone moves in, and the move-in draft
        foreach (Tenant tenant in added)
        {
            people.Add(ownerId, tenant);
        }

        foreach (Tenant tenant in tenants)
        {
            WorkflowSteps.Try(problems, $"{tenant.LastName} {tenant.FirstName}", () => tenant.MoveIn(room));
        }

        WorkflowSteps.ThrowIfAny(problems);
        (int year, int month) = WorkflowSteps.PeriodOf(room.Area, movedInOn);
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        Invoice? draft = WorkflowSteps.Try(problems, where, () => room.CreateInvoice(year, month, movedInOn));
        WorkflowSteps.ThrowIfAny(problems);

        Audit(ownerId, room.Id);
        await SaveAsync(cancellationToken);
        return new TakenIn(lease, tenants, draft!);
    }

    /// <summary>
    /// Get a room ready for its tenants to leave on the last day of a period (ADR-44): record every meter on that day, put the lease's
    /// deposit back on the tab as a negative DEPOSIT charge, add the owner's amounts (such as a repair), and make the final draft of
    /// that period: the new usage and the tab. Rent already paid is not given back. The owner reviews it, then calls
    /// <see cref="MoveOutAsync"/>.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P2".</param>
    /// <param name="lastDay">The last day of a period, the day before the collection day.</param>
    /// <param name="lines">Every meter's reading on the last day, such as ELEC 1290, and the owner's amounts, such as REPAIR 300000 "broken window".</param>
    /// <param name="cancellationToken">Stops the workflow.</param>
    /// <returns>The final draft.</returns>
    /// <exception cref="WorkflowException">A step broke a rule; nothing was saved.</exception>
    public async Task<Invoice> PrepareMoveOutAsync(
        Guid ownerId, string roomCode, DateOnly lastDay, IReadOnlyList<BillLine> lines, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lines);
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        string where = WorkflowSteps.CodeOf(room);
        List<WorkflowProblem> problems = new List<WorkflowProblem>();
        Document? lease = await LeaseInForceAsync(problems, room, lastDay, cancellationToken);
        WorkflowSteps.ThrowIfAny(problems);

        (int year, int month) = WorkflowSteps.PeriodOf(room.Area, lastDay);
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        if (WorkflowSteps.Find(room, InvoiceStatus.Draft, year, month) is not null)
        {
            problems.Add(new WorkflowProblem(where, WorkflowException.DraftExists, $"{where} already has a draft for {month}/{year}."));
            WorkflowSteps.ThrowIfAny(problems);
        }

        WorkflowSteps.ApplyAll(problems, where, room, lines, lastDay);
        decimal deposit = ((Lease)lease!).Deposit;
        if (deposit > 0 && DepositGivenBack(room, lastDay, room.Tab) == 0)
        {
            WorkflowSteps.Try(problems, $"{where} DEPOSIT", () => RoomService.AddCharge(room, Area.DepositCode, -deposit, lastDay, note: null));
        }

        CheckDeposit(problems, where, room, (Lease)lease, lastDay, room.Tab);
        WorkflowSteps.ThrowIfAny(problems);
        // the room was loaded for the draft check above; the draft is made from what is in memory
        Invoice? draft = WorkflowSteps.Try(problems, where, () => room.CreateInvoice(year, month, movingOut: true));
        WorkflowSteps.ThrowIfAny(problems);

        Audit(ownerId, room.Id);
        await SaveAsync(cancellationToken);
        return draft!;
    }

    /// <summary>
    /// See the tenants out on the last day of a period (ADR-44): issue the final draft made by <see cref="PrepareMoveOutAsync"/>,
    /// record its settlement for exactly what is left (from the tenant, or back to them when the deposit is more), move everyone out
    /// and end the lease. Every earlier invoice of the room must be paid.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="roomCode">The room's full code, such as "AT1_P2".</param>
    /// <param name="lastDay">The last day of the period, as given to <see cref="PrepareMoveOutAsync"/>.</param>
    /// <param name="reason">Why the lease ends, such as "the contract ran out".</param>
    /// <param name="note">A note on the final invoice, such as "deposit sent by bank transfer"; null for none.</param>
    /// <param name="cancellationToken">Stops the workflow.</param>
    /// <returns>The final invoice, issued and settled.</returns>
    /// <exception cref="WorkflowException">A step broke a rule; nothing was saved.</exception>
    public async Task<Invoice> MoveOutAsync(
        Guid ownerId, string roomCode, DateOnly lastDay, string reason, string? note, CancellationToken cancellationToken)
    {
        Room room = await rooms.GetAsync(ownerId, roomCode, cancellationToken);
        string where = WorkflowSteps.CodeOf(room);
        List<WorkflowProblem> problems = new List<WorkflowProblem>();
        Document? lease = await LeaseInForceAsync(problems, room, lastDay, cancellationToken);
        WorkflowSteps.ThrowIfAny(problems);

        (int year, int month) = WorkflowSteps.PeriodOf(room.Area, lastDay);
        await rooms.LoadForInvoiceAsync(room, cancellationToken);
        Invoice? final = WorkflowSteps.Find(room, InvoiceStatus.Draft, year, month);
        if (final is null)
        {
            problems.Add(new WorkflowProblem(where, WorkflowException.NoFinalDraft, $"{where} has no final draft for {month}/{year}."));
        }
        else if (!BillsLatestReadings(final, room))
        {
            problems.Add(new WorkflowProblem(
                where, WorkflowException.NoFinalDraft, $"The draft of {where} for {month}/{year} stops before the latest reading; remove it and prepare the move-out."));
        }
        else
        {
            CheckDeposit(problems, where, room, (Lease)lease!, lastDay, final.Items);
        }

        List<string> owed = room.Invoices
            .Where(invoice => invoice.Status == InvoiceStatus.Issued && invoice.Balance != 0)
            .Select(invoice => $"{invoice.Number} ({invoice.Balance})")
            .ToList();
        if (owed.Count > 0)
        {
            problems.Add(new WorkflowProblem(where, WorkflowException.RoomOwes, $"{where} still owes on {string.Join(", ", owed)}."));
        }

        WorkflowSteps.ThrowIfAny(problems);
        int numbered = await invoices.CountNumberedAsync(ownerId, year, month, cancellationToken);
        InvoiceService.Issue(final!, numbered + 1, lastDay);
        if (final!.Balance != 0)
        {
            final.Pay(final.Balance, lastDay);
        }

        if (!string.IsNullOrWhiteSpace(note))
        {
            final.WriteNote(note);
        }

        foreach (Tenant resident in room.Residents.ToList())
        {
            WorkflowSteps.Try(problems, $"{resident.LastName} {resident.FirstName}", () => resident.MoveOut(room));
        }

        WorkflowSteps.Try(problems, where, () => ((Lease)lease!).End(lastDay, reason));
        WorkflowSteps.ThrowIfAny(problems);

        Audit(ownerId, room.Id);
        await SaveAsync(cancellationToken);
        return final;
    }

    // the whole deposit of the lease is given back, once; what the owner keeps is another charge, so the invoice says why (ADR-55)
    private static void CheckDeposit(List<WorkflowProblem> problems, string where, Room room, Lease lease, DateOnly lastDay, IEnumerable<Charge> charges)
    {
        decimal givenBack = DepositGivenBack(room, lastDay, charges);
        if (givenBack != lease.Deposit)
        {
            problems.Add(new WorkflowProblem(
                where, WorkflowException.DepositNotGivenBack, $"The final invoice of {where} gives back {givenBack} of the deposit of {lease.Deposit}."));
        }
    }

    // with these charges, and on a final invoice of the same day already issued; an earlier line was a correction, a renewal or another
    // tenant's
    private static decimal DepositGivenBack(Room room, DateOnly lastDay, IEnumerable<Charge> charges)
    {
        Guid depositTypeId = room.Area.TypeOf(Area.DepositCode).Id;
        IEnumerable<Charge> issued = room.Invoices.Where(invoice => invoice.Status == InvoiceStatus.Issued)
            .SelectMany(invoice => invoice.Items)
            .Where(item => item.AddedOn == lastDay);
        return -charges.Concat(issued).Where(item => item.ChargeTypeId == depositTypeId && item.Amount < 0).Sum(item => item.Amount);
    }

    // nobody is left to bill what a meter shows after the final invoice (ADR-54)
    private static bool BillsLatestReadings(Invoice final, Room room)
    {
        List<MeterSegment> segments = final.Items.SelectMany(item => item.MeterSegments ?? []).ToList();
        return room.Meters.Where(meter => meter.IsInUse)
            .All(meter => segments.Exists(segment => segment.MeterId == meter.Id && segment.To == meter.Readings[^1]));
    }

    // the room's lease in force, and the day must be the last of a period
    private async Task<Lease?> LeaseInForceAsync(List<WorkflowProblem> problems, Room room, DateOnly lastDay, CancellationToken cancellationToken)
    {
        string where = WorkflowSteps.CodeOf(room);
        Document? last = await documents.FindLastLeaseAsync(room.Id, cancellationToken);
        if (last is null || !((Lease)last).IsActive)
        {
            problems.Add(new WorkflowProblem(where, WorkflowException.RoomNotLet, $"{where} has no lease in force."));
        }

        if (lastDay.AddDays(1).Day != room.Area.CollectionDay)
        {
            problems.Add(new WorkflowProblem(
                where, WorkflowException.NotPeriodEnd, $"{lastDay} is not the last day of a period in {room.Area.Code}, which collects on day {room.Area.CollectionDay}."));
        }

        return last as Lease;
    }
}
