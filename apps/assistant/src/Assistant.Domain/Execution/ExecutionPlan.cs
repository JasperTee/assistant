namespace Assistant.Domain.Execution;

/// <summary>A validated, acyclic starting plan. Every step must fit the original authority and limits.</summary>
public sealed class ExecutionPlan
{
    public ExecutionPlan(ActionScope scope, AnalysisLimits limits, IEnumerable<ExecutionStep> steps)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(steps);
        limits.Validate();
        Scope = scope;
        Limits = limits;
        Dictionary<Guid, ExecutionStep> unique = [];
        foreach (ExecutionStep step in steps)
        {
            if (step is null || !unique.TryAdd(step.Id, step))
            {
                throw new AssistantException(AssistantError.InvalidPlan);
            }

            limits.Check(step.Strategy, scope.Require(step.Operation).Risk, 0, unique.Count);
        }

        ValidateDependencies(unique);
        Steps = Array.AsReadOnly(unique.Values.ToArray());
    }

    public IReadOnlyList<ExecutionStep> Steps { get; }
    public ActionScope Scope { get; }
    public AnalysisLimits Limits { get; }

    private static void ValidateDependencies(Dictionary<Guid, ExecutionStep> steps)
    {
        Dictionary<Guid, List<Guid>> dependents = steps.Keys.ToDictionary(id => id, _ => new List<Guid>());
        Dictionary<Guid, int> pending = [];
        Queue<Guid> ready = new Queue<Guid>();
        foreach (ExecutionStep step in steps.Values)
        {
            pending.Add(step.Id, step.Prerequisites.Count);
            if (step.Prerequisites.Count == 0)
            {
                ready.Enqueue(step.Id);
            }

            foreach (Guid prerequisite in step.Prerequisites)
            {
                if (!dependents.TryGetValue(prerequisite, out List<Guid>? next))
                {
                    throw new AssistantException(AssistantError.InvalidPlan);
                }

                next.Add(step.Id);
            }
        }

        int visited = 0;
        while (ready.TryDequeue(out Guid id))
        {
            visited++;
            foreach (Guid next in dependents[id])
            {
                if (--pending[next] == 0)
                {
                    ready.Enqueue(next);
                }
            }
        }

        if (visited == 0 || visited != steps.Count)
        {
            throw new AssistantException(AssistantError.InvalidPlan);
        }
    }
}
