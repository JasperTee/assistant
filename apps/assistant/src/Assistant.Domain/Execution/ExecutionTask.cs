namespace Assistant.Domain.Execution;

/// <summary>
/// Owns one plan's transitions. Callers supply the current trusted scope and time at each dispatch.
/// The host must persist transitions atomically and fence competing copies of the same task.
/// </summary>
public sealed class ExecutionTask
{
    private readonly Lock _gate = new Lock();
    private readonly ExecutionPlan _plan;
    private readonly ExecutionBudget _budget;
    private readonly Dictionary<Guid, StepProgress> _steps;
    private bool _cancelled;
    private int _version = 1;

    public ExecutionTask(Guid id, ExecutionPlan plan, DateTimeOffset deadline, ResourceUsage capacity)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (id == Guid.Empty)
        {
            throw new AssistantException(AssistantError.InvalidPlan);
        }

        Id = id;
        Deadline = deadline;
        _plan = plan;
        _budget = new ExecutionBudget(capacity);
        _steps = plan.Steps.ToDictionary(step => step.Id, step => new StepProgress(step, 0));
    }

    public Guid Id { get; }
    public DateTimeOffset Deadline { get; }
    public int PlanVersion { get { lock (_gate) { return _version; } } }
    public ResourceUsage Available { get { lock (_gate) { return _budget.Available; } } }

    public ExecutionStatus Status
    {
        get
        {
            lock (_gate)
            {
                if (Has(StepStatus.NeedsReconciliation))
                {
                    return ExecutionStatus.NeedsReconciliation;
                }

                if (Has(StepStatus.Running))
                {
                    return _cancelled ? ExecutionStatus.CancelRequested : ExecutionStatus.Running;
                }

                if (_steps.Values.All(item => item.Status == StepStatus.Succeeded))
                {
                    return ExecutionStatus.Succeeded;
                }

                if (_cancelled || Has(StepStatus.Failed))
                {
                    if (Has(StepStatus.Succeeded))
                    {
                        return ExecutionStatus.PartiallyCompleted;
                    }

                    return Has(StepStatus.Failed) ? ExecutionStatus.Failed : ExecutionStatus.Cancelled;
                }

                if (Has(StepStatus.AwaitingApproval))
                {
                    return ExecutionStatus.AwaitingApproval;
                }

                return Has(StepStatus.WaitingRetry) ? ExecutionStatus.WaitingRetry : ExecutionStatus.Pending;
            }
        }
    }

    public StepSnapshot Inspect(Guid stepId)
    {
        lock (_gate)
        {
            StepProgress item = Step(stepId);
            return new StepSnapshot(new OperationId(Id, stepId), item.Status, item.Latest, item.RetryAt);
        }
    }

    /// <summary>Append read-only analysis under a running parent. Existing approvals bind to the old plan.</summary>
    public void AddChild(Attempt parent, ExecutionStep child, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(child);
        lock (_gate)
        {
            EnsureActive(now);
            StepProgress source = Match(parent, StepStatus.Running, now);
            if (source.Step.Strategy != ExecutionStrategy.BoundedAnalysis || _steps.ContainsKey(child.Id)
                || !child.Prerequisites.Contains(source.Step.Id) || child.Prerequisites.Any(id => !_steps.ContainsKey(id)))
            {
                throw new AssistantException(AssistantError.InvalidPlan);
            }

            int depth = source.Depth + 1;
            _plan.Limits.Check(child.Strategy, _plan.Scope.Require(child.Operation).Risk, depth, _steps.Count + 1);
            _steps.Add(child.Id, new StepProgress(child, depth));
            _version++;
            foreach (StepProgress item in _steps.Values.Where(item => item.Approval is not null))
            {
                item.Approval = null;
                item.Status = StepStatus.Pending;
            }
        }
    }

    public Guid RequestApproval(ActionBinding action, ActionScope current, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        lock (_gate)
        {
            StepProgress item = Validate(action, current, now);
            if (action.Policy.Risk == RiskLevel.Read || expiresAt <= now || expiresAt > Deadline)
            {
                throw new AssistantException(AssistantError.InvalidApproval);
            }

            item.Approval = new Approval(action, now, expiresAt);
            item.Status = StepStatus.AwaitingApproval;
            return item.Approval.Id;
        }
    }

    public void Approve(Guid approvalId, ActionBinding action, ActionScope current, DateTimeOffset now)
    {
        lock (_gate)
        {
            StepProgress item = Validate(action, current, now);
            RequireApproval(item).Approve(approvalId, action, now);
            item.Status = StepStatus.Approved;
        }
    }

    public void Reject(Guid approvalId, ActionBinding action, ActionScope current, DateTimeOffset now)
    {
        lock (_gate)
        {
            StepProgress item = Validate(action, current, now);
            RequireApproval(item).CheckPending(approvalId, action, now);
            CancelPending();
        }
    }

    /// <summary>Reserve and consume under the same lock. A rejected start spends neither.</summary>
    public Attempt Start(ActionBinding action, ActionScope current, ResourceUsage reservation, DateTimeOffset now)
    {
        lock (_gate)
        {
            StepProgress item = Validate(action, current, now);
            if (action.Policy.Risk != RiskLevel.Read)
            {
                RequireApproval(item).RequireApproved(action, now);
            }

            if (_steps.Values.Count(step => step.Status == StepStatus.Running) >= _plan.Limits.MaxConcurrent)
            {
                throw new AssistantException(AssistantError.AnalysisLimit);
            }

            OperationId operation = new OperationId(Id, item.Step.Id);
            Attempt attempt = new Attempt(Guid.CreateVersion7(), operation, (item.Latest?.Number ?? 0) + 1, now);
            _budget.Reserve(attempt.Id, reservation);
            item.Approval = null;
            item.Status = StepStatus.Running;
            item.Latest = attempt;
            item.Dispatched = action;
            return attempt;
        }
    }

    /// <summary>SafeToRetry requires a verified absence of effects. Unknown effects always require reconciliation.</summary>
    public void Finish(Attempt attempt, AttemptOutcome outcome, DateTimeOffset now, DateTimeOffset? retryAt = null)
    {
        lock (_gate)
        {
            StepProgress item = Match(attempt, StepStatus.Running, now);
            if (outcome == AttemptOutcome.SafeToRetry && (retryAt is null || retryAt < now))
            {
                throw new AssistantException(AssistantError.InvalidTransition);
            }

            bool canRetry = !_cancelled && !Has(StepStatus.Failed)
                && attempt.Number < _plan.Limits.MaxAttemptsPerStep && retryAt < Deadline;
            item.Status = outcome switch
            {
                AttemptOutcome.Succeeded => StepStatus.Succeeded,
                AttemptOutcome.Failed => StepStatus.Failed,
                AttemptOutcome.SafeToRetry when _cancelled => StepStatus.Cancelled,
                AttemptOutcome.SafeToRetry when canRetry => StepStatus.WaitingRetry,
                AttemptOutcome.SafeToRetry => StepStatus.Failed,
                _ => StepStatus.NeedsReconciliation,
            };
            item.RetryAt = item.Status == StepStatus.WaitingRetry ? retryAt : null;
            if (item.Status == StepStatus.Failed)
            {
                CancelPending();
            }
        }
    }

    public void Reconcile(Attempt attempt, bool verifiedSuccess, DateTimeOffset now)
    {
        lock (_gate)
        {
            StepProgress item = Match(attempt, StepStatus.NeedsReconciliation, now);
            item.Status = verifiedSuccess ? StepStatus.Succeeded : StepStatus.Failed;
            if (!verifiedSuccess)
            {
                CancelPending();
            }
        }
    }

    /// <summary>Leave the full reservation held until the charge is known, even after task completion.</summary>
    public void Settle(Guid attemptId, ResourceUsage actual)
    {
        lock (_gate)
        {
            if (_steps.Values.Any(item => item.Status == StepStatus.Running && item.Latest?.Id == attemptId))
            {
                throw new AssistantException(AssistantError.InvalidSettlement);
            }

            _budget.Settle(attemptId, actual);
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            CancelPending();
        }
    }

    private void CancelPending()
    {
        _cancelled = true;
        foreach (StepProgress item in _steps.Values)
        {
            if (item.Status is StepStatus.Pending or StepStatus.AwaitingApproval or StepStatus.Approved or StepStatus.WaitingRetry)
            {
                item.Approval = null;
                item.RetryAt = null;
                item.Status = StepStatus.Cancelled;
            }
        }
    }

    private bool Has(StepStatus status) => _steps.Values.Any(item => item.Status == status);

    private StepProgress Step(Guid id) => _steps.TryGetValue(id, out StepProgress? item)
        ? item : throw new AssistantException(AssistantError.InvalidPlan);

    private static Approval RequireApproval(StepProgress item) =>
        item.Approval ?? throw new AssistantException(AssistantError.InvalidApproval);

    private StepProgress Match(Attempt attempt, StepStatus status, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        StepProgress item = Step(attempt.Operation.StepId);
        if (item.Status != status || item.Latest != attempt || now < attempt.StartedAt)
        {
            throw new AssistantException(AssistantError.AttemptMismatch);
        }

        return item;
    }

    private void EnsureActive(DateTimeOffset now)
    {
        if (now >= Deadline)
        {
            throw new AssistantException(AssistantError.DeadlineReached);
        }

        if (_cancelled || Has(StepStatus.Failed) || Has(StepStatus.NeedsReconciliation))
        {
            throw new AssistantException(AssistantError.InvalidTransition);
        }
    }

    private StepProgress Validate(ActionBinding action, ActionScope current, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(current);
        EnsureActive(now);
        StepProgress item = Step(action.StepId);
        string operation = item.Step.Operation;
        if (action.TaskId != Id || action.OwnerId != _plan.Scope.OwnerId || action.OwnerId != current.OwnerId
            || action.PlanVersion != _version || action.Policy != _plan.Scope.Require(operation)
            || action.Policy != current.Require(operation) || string.IsNullOrWhiteSpace(action.Destination)
            || string.IsNullOrWhiteSpace(action.ArgumentsDigest) || string.IsNullOrWhiteSpace(action.RecordVersion))
        {
            throw new AssistantException(AssistantError.AccessDenied);
        }

        if (item.Status is not (StepStatus.Pending or StepStatus.AwaitingApproval or StepStatus.Approved or StepStatus.WaitingRetry)
            || item.RetryAt > now || (item.Dispatched is { } previous && previous with { PlanVersion = _version } != action))
        {
            throw new AssistantException(AssistantError.InvalidTransition);
        }

        if (item.Step.Prerequisites.Any(id => Step(id).Status != StepStatus.Succeeded))
        {
            throw new AssistantException(AssistantError.PrerequisiteMissing);
        }

        return item;
    }
}
