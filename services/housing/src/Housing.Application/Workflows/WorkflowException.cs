namespace Housing.Application.Workflows;

/// <summary>
/// A workflow checked every step before saving and found problems, so it changed nothing: 40x (ADR-15, ADR-42). Each problem says
/// where it is and which rule it broke, a domain rule (such as 325, a meter with no new reading) or a workflow rule below, so the
/// app's LLM can ask the owner about all of them at once.
/// </summary>
public sealed class WorkflowException : HousingException
{
    public static readonly HousingError NothingDone = new HousingError(401, "The workflow found problems and changed nothing; each problem is listed.");
    public static readonly HousingError ReadingNotWhole = new HousingError(402, "A metered charge type takes the meter's new reading, a whole number of 0 or more.");
    public static readonly HousingError RoomNotLet = new HousingError(403, "Billing an area takes data only for rooms with a lease in force; sign the room's lease first.");
    public static readonly HousingError DraftExists = new HousingError(404, "The room already has a draft for this period; remove the draft (and any wrong reading) before billing it again.");
    public static readonly HousingError PeriodIssued = new HousingError(405, "The room's invoice for this period is already issued; a final invoice is made with CreateInvoice.");
    public static readonly HousingError NotPeriodEnd = new HousingError(406, "A tenant moves out only on the last day of a period, the day before the collection day; rent already paid is not given back.");
    public static readonly HousingError NoFinalDraft = new HousingError(407, "Prepare the move-out first: its final draft is what is issued and settled at move-out.");
    public static readonly HousingError RoomOwes = new HousingError(408, "A tenant moves out only once every earlier invoice of the room is paid.");
    public static readonly HousingError DepositNotGivenBack = new HousingError(409, "The final invoice gives the whole deposit of the lease back, once; what the owner keeps for damage is a charge of its own.");

    /// <summary>Create the exception.</summary>
    /// <param name="error">Which rule, one of the fields above.</param>
    /// <param name="problems">Every problem found, at least one.</param>
    public WorkflowException(HousingError error, IReadOnlyList<WorkflowProblem> problems)
        : base(error, Describe(problems), 400)
    {
        Problems = problems;
    }

    /// <summary>Every problem found, in the order the workflow met them.</summary>
    public IReadOnlyList<WorkflowProblem> Problems { get; }

    private static string Describe(IReadOnlyList<WorkflowProblem> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        ArgumentOutOfRangeException.ThrowIfZero(problems.Count);
        return $"{problems.Count} problem(s), nothing changed: "
            + string.Join("; ", problems.Select(problem => $"{problem.Where}: {problem.Message} ({problem.Error.Code})"));
    }
}
