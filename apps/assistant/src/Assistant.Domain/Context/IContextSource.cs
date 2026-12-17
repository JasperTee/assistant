namespace Assistant.Domain.Context;

/// <summary>Resolve only the revision available to this audience at the supplied instant.</summary>
public interface IContextSource
{
    ContextReference? Resolve(ContextScope audience, DateTimeOffset now);
}
