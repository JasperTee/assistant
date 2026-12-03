namespace Housing.Infrastructure.Repositories;

/// <summary>
/// The owner filter every query goes through, written once: an owner sees only their own rooms, invoices and people, and another
/// owner's data is never found (ADR-24). Rooms belong to an owner through their area, invoices through their room, people by the
/// owner they were added for.
/// </summary>
internal static class OwnerScope
{
    /// <summary>The owner's rooms, removed ones included.</summary>
    /// <param name="rooms">Every room.</param>
    /// <param name="ownerId">The owner.</param>
    /// <returns>The owner's rooms.</returns>
    public static IQueryable<Room> Of(this IQueryable<Room> rooms, Guid ownerId) =>
        rooms.Where(room => EF.Property<Area>(room, "_area").OwnerId == ownerId);

    /// <summary>The owner's invoices: those of the owner's rooms.</summary>
    /// <param name="invoices">Every invoice.</param>
    /// <param name="db">The context, for the rooms.</param>
    /// <param name="ownerId">The owner.</param>
    /// <returns>The owner's invoices.</returns>
    public static IQueryable<Invoice> Of(this IQueryable<Invoice> invoices, HousingDbContext db, Guid ownerId)
    {
        IQueryable<Room> owned = db.Rooms.Of(ownerId);
        return invoices.Where(invoice => owned.Any(room => room.Id == invoice.RoomId));
    }

    /// <summary>The owner's people: the owner and their tenants.</summary>
    /// <typeparam name="TPerson">Person, Owner or Tenant.</typeparam>
    /// <param name="people">Every person of that kind.</param>
    /// <param name="ownerId">The owner.</param>
    /// <returns>The owner's people of that kind.</returns>
    public static IQueryable<TPerson> Of<TPerson>(this IQueryable<TPerson> people, Guid ownerId)
        where TPerson : Person =>
        people.Where(person => EF.Property<Guid>(person, "OwnerId") == ownerId);
}
