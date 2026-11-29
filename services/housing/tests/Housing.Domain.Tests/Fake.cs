namespace Housing.Domain.Tests;

// fake people, papers and numbers only
internal static class Fake
{
    public static readonly LeaseParty Landlord = new("Owner A", "000000000001", "0900000001", "1 Test Street");

    public static readonly LeaseParty Renter = new("Tenant A", "000000000002", "0900000002", "2 Test Street", new DateOnly(2000, 1, 1));

    public static Area Area(FirstInvoice firstInvoice = FirstInvoice.IssueAtOnce) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, 5, firstInvoice);

    public static ContactDetail Contact(string phone = "0900000000") => new(Guid.CreateVersion7(), phone);

    public static Owner Owner() => new(Guid.CreateVersion7(), "Owner A", Contact("0900000001"));

    public static Tenant Tenant(string name = "Tenant A", bool withPhone = true)
    {
        var tenant = new Tenant(Guid.CreateVersion7(), name);
        if (withPhone)
        {
            tenant.AddDocument(Contact());
        }

        return tenant;
    }

    public static Lease Lease(DateOnly startOn, DateOnly? contractEndOn = null, decimal rent = 3_000_000m, DateOnly? movedInOn = null) =>
        new(Guid.CreateVersion7(), "HD-TEST-001", startOn, Landlord, Renter, "Room 1, 1 Test Street",
            startOn, contractEndOn ?? startOn.AddYears(1).AddDays(-1), rent, 3_000_000m, movedInOn: movedInOn);

    // the owner signs a lease for the room with one tenant
    public static Lease Sign(Room room, DateOnly startOn, DateOnly? contractEndOn = null, decimal rent = 3_000_000m, DateOnly? movedInOn = null)
    {
        var lease = Lease(startOn, contractEndOn, rent, movedInOn);
        Owner().SignLease(room, [Tenant()], lease);
        return lease;
    }
}
