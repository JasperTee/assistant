using Assistant.Application.Ports;
using Assistant.Contracts;
using Assistant.Domain.Execution;
using Assistant.Domain.Execution.Schedules;
using PersonalAssistant = Assistant.Domain.Assistants.Assistant;

namespace Assistant.Application;

/// <summary>Run commands, model requests and claimed schedules through the same guards.</summary>
public sealed class TaskRunner(IToolClient tools, IScheduleRepository schedules,
    Func<Guid, ExecutionTask, CancellationToken, Task<bool>>? tryConsumeConfirmation = null)
{
    public Task<IReadOnlyList<ToolResult>> RunAsync(PersonalAssistant assistant,
        IReadOnlyList<ExecutionTask> tasks, CancellationToken cancellationToken) =>
        RunAsync(assistant, tasks, null, cancellationToken);

    /// <summary>Continue after a business rejection only when the caller handles its code.</summary>
    internal async Task<IReadOnlyList<ToolResult>> RunAsync(PersonalAssistant assistant,
        IReadOnlyList<ExecutionTask> tasks, Action<Guid, int>? reportError, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assistant);
        ArgumentNullException.ThrowIfNull(tasks);
        cancellationToken.ThrowIfCancellationRequested();

        ExecutionTask[] batch = tasks.ToArray();
        HashSet<Guid> ids = [];
        foreach (ExecutionTask task in batch)
        {
            if (task is null || !ids.Add(task.Id))
            {
                throw new ArgumentException("Each task must be present and have a unique ID in the batch.", nameof(tasks));
            }

            if (!assistant.CanUse(task.Operation))
            {
                throw new RunnerException(RunnerException.ToolDenied);
            }
        }

        List<ToolResult> results = new List<ToolResult>(batch.Length);
        foreach (ExecutionTask task in batch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await AuthorizeAsync(assistant.Id, task, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ToolResult result;
            try
            {
                result = await tools.InvokeAsync(assistant.Id, task, cancellationToken);
            }
            catch (UnauthorizedAccessException)
            {
                throw new RunnerException(RunnerException.ToolDenied);
            }
            catch (ToolException error) when (reportError is not null)
            {
                reportError(task.Id, error.Code);
                continue;
            }

            if (result?.TaskId != task.Id || result.Content is null)
            {
                throw new RunnerException(RunnerException.InvalidToolResult);
            }

            results.Add(result);
        }

        return results.AsReadOnly();
    }

    private async Task AuthorizeAsync(Guid assistantId, ExecutionTask task, CancellationToken cancellationToken)
    {
        RiskLevel risk;
        try
        {
            risk = await tools.GetAuthorizedRiskAsync(assistantId, task, cancellationToken);
        }
        catch (UnauthorizedAccessException)
        {
            throw new RunnerException(RunnerException.ToolDenied);
        }

        switch (risk)
        {
            case RiskLevel.Read:
                return;
            case RiskLevel.WriteSelf:
            case RiskLevel.External:
                cancellationToken.ThrowIfCancellationRequested();
                if (tryConsumeConfirmation is null || !await tryConsumeConfirmation(assistantId, task, cancellationToken))
                {
                    throw new RunnerException(RunnerException.ConfirmationRequired);
                }

                return;
            default:
                throw new RunnerException(RunnerException.ToolDenied);
        }
    }

    /// <summary>Ask the store to authorize and claim one occurrence before running its tasks.</summary>
    public async Task<IReadOnlyList<ToolResult>> RunDueAsync(PersonalAssistant assistant, Schedule schedule,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(assistant);
        ArgumentNullException.ThrowIfNull(schedule);
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ExecutionTask> tasks = await schedules.TakeDueTasksAsync(assistant.Id, schedule.Id,
            schedule.NextRunAt, now, cancellationToken);
        return await RunAsync(assistant, tasks, cancellationToken);
    }
}
