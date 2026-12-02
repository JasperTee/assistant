namespace Housing.Domain.Tests;

// fake people, papers and numbers only
internal static class Fake
{
    public static readonly LeaseParty OwnerParty = new LeaseParty("Owner", "A", "000000000001", "0900000001", "1 Test Street");

    public static readonly LeaseParty TenantParty = new LeaseParty("Tenant", "A", "000000000002", "0900000002", "2 Test Street", new DateOnly(2000, 1, 1));

    public static Area Area() => new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, 5);

    public static ContactDetail Contact(string phone = "0900000000") => new(Guid.CreateVersion7(), ContactKind.Phone, phone);

    // a room let from 1/11/2026 with this rent and a deposit of 3,000,000; the lease sets both on the room
    public static (Room Room, ChargeType Rent, ChargeType Deposit) RentedRoom(decimal rent = 3_000_000m)
    {
        Area area = Area();
        Room room = area.AddRoom("Room 1");
        Sign(area, room, new DateOnly(2026, 11, 1), rent: rent);
        return (room, Type(area, "Rent"), Type(area, "Deposit"));
    }

    // one of the area's charge types by name, such as the default "Rent" and "Deposit"
    public static ChargeType Type(Area area, string name) => area.ChargeTypes.Single(type => type.Name == name);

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
        new(Guid.CreateVersion7(), "HD-TEST-001", startOn, OwnerParty, TenantParty,
            startOn, contractEndOn ?? startOn.AddYears(1).AddDays(-1), rent, 3_000_000m);

    // the owner signs a lease for a room of the area with one tenant; the rent and deposit go to the area's default types
    public static Lease Sign(Area area, Room room, DateOnly startOn, DateOnly? contractEndOn = null, decimal rent = 3_000_000m)
    {
        Document lease = Lease(startOn, contractEndOn, rent);
        Owner().SignLease(room, [Tenant()], (Lease)lease, Type(area, "Rent").Id, Type(area, "Deposit").Id);
        return (Lease)lease;
    }
}
