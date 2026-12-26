namespace Assistant.Application.Ports;

/// <summary>A definite business rejection reported by a tool's service in its own code range.</summary>
public sealed class ToolException : Exception
{
    /// <summary>Use the registered service name and a safe explanation without raw request or response content.</summary>
    public ToolException(string service, int code, string explanation) : base(explanation)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(service);
        ArgumentException.ThrowIfNullOrWhiteSpace(explanation);
        Service = service;
        Code = code;
    }

    public string Service { get; }
    public int Code { get; }
    public string Explanation => Message;
}
