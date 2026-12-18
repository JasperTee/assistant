using System.Security.Cryptography;
using System.Text;

namespace Assistant.Application.Execution;

internal static class PlanBuilder
{
    internal static (ExecutionTask Work, ActionBinding Action) Build(RequestContext request, RequestContext.Access access,
        ToolDefinition tool, ToolCall call, ResourceUsage remaining)
    {
        ActionPolicy policy = tool.Contract.Policy;
        ExecutionStep step = new ExecutionStep(Guid.CreateVersion7(), policy.Operation, ExecutionStrategy.Direct);
        ExecutionPlan plan = new ExecutionPlan(access.Grants, new AnalysisLimits(1, 0, 1, 1), [step]);
        ExecutionTask work = new ExecutionTask(request.TaskId, plan, request.Deadline, remaining);
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(call.Key)));
        ActionBinding action = new ActionBinding(access.Grants.OwnerId, work.Id, step.Id, work.PlanVersion, policy,
            access.ServiceOwnerId.ToString("D"), digest, access.RevisionId.ToString("D"));
        return (work, action);
    }
}
