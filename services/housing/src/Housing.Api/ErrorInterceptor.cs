using System.Globalization;
using System.Reflection;
using Google.Protobuf.WellKnownTypes;
using Google.Rpc;
using Grpc.Core.Interceptors;

namespace Housing.Api;

/// <summary>
/// Turns what a use case throws into a gRPC status the app can act on (ADR-46):
/// <list type="bullet">
/// <item>a rule whose name ends in "NotFound" (such as 108, room not found): NOT_FOUND;</item>
/// <item>any other rule: FAILED_PRECONDITION;</item>
/// <item>a workflow's problems (401): FAILED_PRECONDITION, with every problem as a violation (type = rule, subject = where);</item>
/// <item>an argument mistake (a bad day, amount or id, a missing field): INVALID_ARGUMENT;</item>
/// <item>two calls saving the same code at once (<see cref="SaveConflictException"/>, from the unit of work): ABORTED, to try again.</item>
/// </list>
/// A rule's status carries an ErrorInfo detail: reason = the rule's number, domain = "housing", metadata "explanation" = what the rule
/// says; the status message holds the facts. Anything else is a bug and stays INTERNAL.
/// </summary>
public sealed class ErrorInterceptor : Interceptor
{
    private const string Domain = "housing";

    private static readonly HashSet<int> NotFoundRules = typeof(HousingException).Assembly.GetTypes()
        .Where(type => type.IsSubclassOf(typeof(HousingException)))
        .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static))
        .Where(field => field.FieldType == typeof(HousingError) && field.Name.EndsWith("NotFound", StringComparison.Ordinal))
        .Select(field => ((HousingError)field.GetValue(null)!).Code)
        .ToHashSet();

    /// <inheritdoc/>
    public override async Task<TResponse> UnaryServerHandler<TRequest, TResponse>(
        TRequest request, ServerCallContext context, UnaryServerMethod<TRequest, TResponse> continuation)
    {
        ArgumentNullException.ThrowIfNull(continuation);
        try
        {
            return await continuation(request, context);
        }
        catch (WorkflowException exception)
        {
            throw Broken(StatusCode.FailedPrecondition, exception, exception.Problems);
        }
        catch (HousingException exception)
        {
            StatusCode code = NotFoundRules.Contains(exception.Error.Code) ? StatusCode.NotFound : StatusCode.FailedPrecondition;
            throw Broken(code, exception, []);
        }
        catch (ArgumentException exception)
        {
            throw new RpcException(new Grpc.Core.Status(StatusCode.InvalidArgument, exception.Message));
        }
        catch (SaveConflictException exception)
        {
            throw new RpcException(new Grpc.Core.Status(StatusCode.Aborted, exception.Message));
        }
    }

    private static RpcException Broken(StatusCode code, HousingException exception, IReadOnlyList<WorkflowProblem> problems)
    {
        Google.Rpc.Status status = new Google.Rpc.Status { Code = (int)code, Message = exception.Message };
        ErrorInfo info = new ErrorInfo { Reason = Number(exception.Error), Domain = Domain };
        info.Metadata["explanation"] = exception.Error.Explanation;
        status.Details.Add(Any.Pack(info));
        if (problems.Count > 0)
        {
            PreconditionFailure failure = new PreconditionFailure();
            failure.Violations.Add(problems.Select(problem => new PreconditionFailure.Types.Violation
            {
                Type = Number(problem.Error),
                Subject = problem.Where,
                Description = problem.Message,
            }));
            status.Details.Add(Any.Pack(failure));
        }

        return status.ToRpcException();
    }

    private static string Number(HousingError error) => error.Code.ToString(CultureInfo.InvariantCulture);
}
