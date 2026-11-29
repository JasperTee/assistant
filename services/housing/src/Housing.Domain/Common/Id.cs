using System.Diagnostics.CodeAnalysis;

namespace Housing.Domain.Common;

/// <summary>A typed id: an <c>Id&lt;Lease&gt;</c> cannot be passed where an <c>Id&lt;Tenant&gt;</c> is expected, so a mixed-up id fails the build (ADR-13).</summary>
/// <typeparam name="T">The kind of object the id belongs to.</typeparam>
/// <param name="Value">The Guid v7 underneath; never shown to users.</param>
public readonly record struct Id<T>(Guid Value)
{
    /// <summary>A new time-ordered id (Guid v7), so PostgreSQL indexes stay fast.</summary>
    /// <returns>The new id.</returns>
    [SuppressMessage("Design", "CA1000:Do not declare static members on generic types", Justification = "Id<Room>.New() reads as intended and names the type at the call site.")]
    public static Id<T> New() => new(Guid.CreateVersion7());

    /// <inheritdoc />
    public override string ToString() => Value.ToString();
}
