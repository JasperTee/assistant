namespace Housing.Domain.Tests;

// fake people, papers and numbers only
public class LeaseTests
{
    private static readonly DateOnly Jan1 = new DateOnly(2026, 1, 1);
    private static readonly DateOnly Dec31 = new DateOnly(2026, 12, 31);

    private static Lease Sign(DateOnly startOn)
    {
        Area area = Fake.Area();
        return Fake.Sign(area, area.AddRoom("Room 1"), startOn);
    }

    [Fact]
    public void SignLease_EmptyRoom_KeptByOwnerAndTenantAndLetsTheRoom()
    {
        Area area = Fake.Area();
        Room room = area.AddRoom("Room 1");
        Person owner = Fake.Owner();
        Person tenant = Fake.Tenant();
        Document lease = Fake.Lease(Jan1);

        ((Owner)owner).SignLease(room, [(Tenant)tenant], (Lease)lease, Fake.Type(area, "Rent").Id, Fake.Type(area, "Deposit").Id);

        Assert.Equal(room.Id, ((Lease)lease).RoomId);
        Assert.Contains(lease, owner.Documents);
        Assert.Contains(lease, tenant.Documents);
        Assert.Equal([owner.Id, tenant.Id], lease.HolderIds);
    }

    [Fact]
    public void SignLease_TenantWithoutPhone_Throws()
    {
        Area area = Fake.Area();
        Room room = area.AddRoom("Room 1");

        Expect.Rule<RoomException>(RoomException.HolderNeedsPhone,
            () => Fake.Owner().SignLease(
                room, [Fake.Tenant(withPhone: false)], Fake.Lease(Jan1), Fake.Type(area, "Rent").Id, Fake.Type(area, "Deposit").Id));
    }

    [Fact]
    public void SignLease_TenantWithEmailOnly_ThrowsUntilAPhoneIsAdded()
    {
        Area area = Fake.Area();
        Room room = area.AddRoom("Room 1");
        Person owner = Fake.Owner();
        Person tenant = Fake.Tenant(withPhone: false);
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), ContactKind.Email, "tenant@example.com"));

        Expect.Rule<RoomException>(RoomException.HolderNeedsPhone,
            () => ((Owner)owner).SignLease(room, [(Tenant)tenant], Fake.Lease(Jan1), Fake.Type(area, "Rent").Id, Fake.Type(area, "Deposit").Id));

        tenant.AddDocument(Fake.Contact());
        ((Owner)owner).SignLease(room, [(Tenant)tenant], Fake.Lease(Jan1), Fake.Type(area, "Rent").Id, Fake.Type(area, "Deposit").Id);
        Assert.Equal(room.Id, tenant.Documents.OfType<Lease>().Single().RoomId);
    }

    [Fact]
    public void SignLease_SameLeaseForTwoRooms_Throws()
    {
        Area area = Fake.Area();
        Document lease = Fake.Sign(area, area.AddRoom("Room 1"), Jan1);

        Expect.Rule<RoomException>(RoomException.LeaseAlreadySigned,
            () => Fake.Owner().SignLease(
                area.AddRoom("Room 2"), [Fake.Tenant()], (Lease)lease, Fake.Type(area, "Rent").Id, Fake.Type(area, "Deposit").Id));
    }

    [Fact]
    public void Lease_ContractEndsBeforeStart_Throws()
    {
        Expect.Rule<RoomException>(RoomException.LeaseEndsBeforeStart, () => Fake.Lease(Dec31, contractEndOn: Jan1));
    }

    [Fact]
    public void SignLease_AfterRenewal_OldEndedNewInForce()
    {
        Area area = Fake.Area();
        Room room = area.AddRoom("Room 1");
        Document first = Fake.Sign(area, room, Jan1, Dec31);

        ((Lease)first).End(Dec31, "Renewed at a new price");
        Document renewed = Fake.Sign(area, room, new DateOnly(2027, 1, 1), rent: 3_200_000m);

        Assert.Equal(Dec31, ((Lease)first).EndedOn);
        Assert.Equal("Renewed at a new price", ((Lease)first).EndReason);
        Assert.Equal(room.Id, ((Lease)renewed).RoomId);
        Assert.True(((Lease)renewed).IsActive);
    }

    [Fact]
    public void SignLease_SetsTheRoomsRentAndDeposit_ARenewalReplacesThem()
    {
        Area area = Fake.Area();
        Room room = area.AddRoom("Room 1");

        Document first = Fake.Sign(area, room, Jan1, Dec31, rent: 3_000_000m);
        Assert.Equal(3_000_000m, room.Prices[Fake.Type(area, "Rent").Id]);
        Assert.Equal(3_000_000m, room.Prices[Fake.Type(area, "Deposit").Id]);
        Assert.Equal(3_000_000m, room.AddCharge(Fake.Type(area, "Deposit").Id, amount: null, Jan1).Amount);

        ((Lease)first).End(Dec31, "Renewed at a new price");
        Fake.Sign(area, room, new DateOnly(2027, 1, 1), rent: 3_200_000m);

        Assert.Equal(3_200_000m, room.Prices[Fake.Type(area, "Rent").Id]);
    }

    [Fact]
    public void SignLease_SameTenantForTwoRooms_Allowed()
    {
        Area area = Fake.Area();
        Person owner = Fake.Owner();
        Person tenant = Fake.Tenant();

        ((Owner)owner).SignLease(area.AddRoom("Room 1"), [(Tenant)tenant], Fake.Lease(Jan1), Fake.Type(area, "Rent").Id, Fake.Type(area, "Deposit").Id);
        ((Owner)owner).SignLease(area.AddRoom("Room 2"), [(Tenant)tenant], Fake.Lease(Jan1), Fake.Type(area, "Rent").Id, Fake.Type(area, "Deposit").Id);

        Assert.Equal(2, tenant.Documents.OfType<Lease>().Count());
    }

    [Fact]
    public void End_Twice_Throws()
    {
        Document lease = Sign(Jan1);
        ((Lease)lease).End(Dec31, "The tenant moved out");

        Expect.Rule<RoomException>(RoomException.LeaseAlreadyEnded, () => ((Lease)lease).End(Dec31, "Ended by the owner"));
    }

    [Fact]
    public void End_WithoutReason_Throws()
    {
        Document lease = Sign(Jan1);

        Assert.Throws<ArgumentException>(() => ((Lease)lease).End(Dec31, " "));
        Assert.True(((Lease)lease).IsActive);
    }
}
