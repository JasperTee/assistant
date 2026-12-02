namespace Housing.Domain.Tests;

// fake people, papers and numbers only
internal static class Fake
{
    public static readonly LeaseParty Landlord = new LeaseParty("Owner", "A", "000000000001", "0900000001", "1 Test Street");

    public static readonly LeaseParty Renter = new LeaseParty("Tenant", "A", "000000000002", "0900000002", "2 Test Street", new DateOnly(2000, 1, 1));

    public static Area Area() => new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, 5);

    public static ContactDetail Contact(string phone = "0900000000") => new(Guid.CreateVersion7(), ContactKind.Phone, phone);

    // a room with its own rent, through the area's per-room "Rent" charge type, and a manual "Deposit" type
    public static (Room Room, ChargeType Rent, ChargeType Deposit) RentedRoom(decimal rent = 3_000_000m)
    {
        Area area = Area();
        ChargeType rentType = area.AddChargeType("Rent", ChargeMethod.PerRoom, unitPrice: null);
        ChargeType deposit = area.AddChargeType("Deposit", ChargeMethod.Manual, unitPrice: null);
        Room room = area.AddRoom("Room 1");
        room.SetPrice(rentType.Id, rent);
        return (room, rentType, deposit);
    }

    public static Owner Owner() => new(Guid.CreateVersion7(), "Owner", "A", Contact("0900000001"));

    public static Tenant Tenant(string firstName = "A", bool withPhone = true)
    {
        Person tenant = new Tenant(Guid.CreateVersion7(), "Tenant", firstName);
        if (withPhone)
        {
            tenant.AddDocument(Contact());
        }

        return (Tenant)tenant;
    }

    public static Lease Lease(DateOnly startOn, DateOnly? contractEndOn = null, decimal rent = 3_000_000m) =>
        new(Guid.CreateVersion7(), "HD-TEST-001", startOn, Landlord, Renter, "Room 1, 1 Test Street",
            startOn, contractEndOn ?? startOn.AddYears(1).AddDays(-1), rent, 3_000_000m);

    // the owner signs a lease for the room with one tenant
    public static Lease Sign(Room room, DateOnly startOn, DateOnly? contractEndOn = null, decimal rent = 3_000_000m)
    {
        Document lease = Lease(startOn, contractEndOn, rent);
        Owner().SignLease(room, [Tenant()], (Lease)lease);
        return (Lease)lease;
    }
}
