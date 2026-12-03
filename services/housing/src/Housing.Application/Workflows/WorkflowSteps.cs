namespace Housing.Application.Workflows;

// what the workflows share: run a step and turn a broken rule into a problem, so the workflow goes on to find the others (ADR-42)
internal static class WorkflowSteps
{
    // stop with every problem found so far; nothing has been saved
    public static void ThrowIfAny(List<WorkflowProblem> problems)
    {
        if (problems.Count > 0)
        {
            throw new WorkflowException(WorkflowException.NothingDone, problems);
        }
    }

    public static async Task<T?> TryAsync<T>(List<WorkflowProblem> problems, string where, Func<Task<T>> step)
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

    public static async Task TryAsync(List<WorkflowProblem> problems, string where, Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (HousingException exception)
        {
            problems.Add(new WorkflowProblem(where, exception.Error, exception.Message));
        }
    }

    public static T? Try<T>(List<WorkflowProblem> problems, string where, Func<T> step)
        where T : class
    {
        try
        {
            return step();
        }
        catch (HousingException exception)
        {
            problems.Add(new WorkflowProblem(where, exception.Error, exception.Message));
            return null;
        }
    }

    public static void Try(List<WorkflowProblem> problems, string where, Action step)
    {
        try
        {
            step();
        }
        catch (HousingException exception)
        {
            problems.Add(new WorkflowProblem(where, exception.Error, exception.Message));
        }
    }

    // one line of a room: a new reading for a metered type, otherwise an amount on the tab; false when it broke a rule
    public static bool Apply(List<WorkflowProblem> problems, string where, Room room, BillLine line, DateOnly day)
    {
        try
        {
            ChargeType type = room.Area.TypeOf(line.ChargeType);
            if (type.Method != ChargeMethod.Metered)
            {
                RoomService.AddCharge(room, type.Code, line.Value, day, line.Note);
                return true;
            }

            if (line.Value is not { } value || value != decimal.Truncate(value) || value < 0 || value > int.MaxValue)
            {
                problems.Add(new WorkflowProblem(where, WorkflowException.ReadingNotWhole, $"{line.Value} is not a meter reading."));
                return false;
            }

            InvoiceService.RecordReading(room, type.Code, day, (int)value);
            return true;
        }
        catch (HousingException exception)
        {
            problems.Add(new WorkflowProblem(where, exception.Error, exception.Message));
            return false;
        }
    }

    // apply every line of a room, each one checked
    public static bool ApplyAll(List<WorkflowProblem> problems, string where, Room room, IReadOnlyList<BillLine> lines, DateOnly day)
    {
        bool applied = true;
        foreach (BillLine line in lines)
        {
            applied &= Apply(problems, $"{where} {line.ChargeType.Trim().ToUpperInvariant()}", room, line, day);
        }

        return applied;
    }

    // the room's invoice of the period with this status; its invoices must be loaded
    public static Invoice? Find(Room room, InvoiceStatus status, int year, int month) =>
        room.Invoices.LastOrDefault(invoice => invoice.Status == status && invoice.Year == year && invoice.Month == month);

    // the billing period a day falls in: from the area's collection day to the day before it next month (ADR-26)
    public static (int Year, int Month) PeriodOf(Area area, DateOnly day)
    {
        DateOnly start = new DateOnly(day.Year, day.Month, area.CollectionDay);
        start = day < start ? start.AddMonths(-1) : start;
        return (start.Year, start.Month);
    }

    // the room's full code, such as "AT1_P1"
    public static string CodeOf(Room room) => $"{room.Area.Code}{Codes.Separator}{room.Code}";
}
