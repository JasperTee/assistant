using System.Globalization;
using Assistant.Application.Housing;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Google.Rpc;
using Grpc.Core;

namespace Assistant.Infrastructure.Housing;

internal static class InvoiceErrors
{
    public static InvoiceResult.Failed From(RpcException failure)
    {
        InvoiceFailure reason = failure.StatusCode switch
        {
            StatusCode.Unauthenticated or StatusCode.PermissionDenied => InvoiceFailure.Denied,
            StatusCode.InvalidArgument => InvoiceFailure.InvalidInput,
            StatusCode.NotFound => InvoiceFailure.NotFound,
            StatusCode.FailedPrecondition => InvoiceFailure.Refused,
            StatusCode.Aborted => InvoiceFailure.Conflict,
            StatusCode.Unavailable or StatusCode.DeadlineExceeded => InvoiceFailure.Unavailable,
            _ => InvoiceFailure.Unexpected,
        };

        Google.Rpc.Status? details = failure.Trailers.GetRpcStatus(ignoreParseError: true);
        if (details is null || details.Code != (int)failure.StatusCode)
        {
            return new InvoiceResult.Failed(reason);
        }

        int? rule = null;
        List<InvoiceViolation> violations = [];
        foreach (Any detail in details.Details)
        {
            try
            {
                if (detail.TryUnpack(out ErrorInfo error) && error.Domain == "housing")
                {
                    rule ??= Code(error.Reason);
                }
                else if (detail.TryUnpack(out PreconditionFailure conditions))
                {
                    foreach (PreconditionFailure.Types.Violation item in conditions.Violations)
                    {
                        if (Code(item.Type) is { } code && !string.IsNullOrWhiteSpace(item.Subject))
                        {
                            violations.Add(new InvoiceViolation(code, item.Subject));
                        }
                    }
                }
            }
            catch (InvalidProtocolBufferException)
            {
                // a corrupt optional detail must not hide the status or other violations
            }
        }

        return new InvoiceResult.Failed(reason, rule, violations);
    }

    private static int? Code(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int code) && code > 0 ? code : null;
}
