namespace Housing.Domain.Tests;

// fake people, papers and numbers only
public class LeaseTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);

    [Fact]
    public void SignLease_EmptyRoom_KeptByOwnerAndTenantAndLetsTheRoom()
    {
        var room = Fake.Area().AddRoom("Room 1");
        var owner = Fake.Owner();
        var tenant = Fake.Tenant();
        var lease = Fake.Lease(Jan1);

        owner.SignLease(room, [tenant], lease);

        Assert.Same(lease, room.CurrentLease);
        Assert.Equal(room.Id, lease.RoomId);
        Assert.Contains(lease, owner.Documents);
        Assert.Contains(lease, tenant.Documents);
        Assert.Equal([owner.Id, tenant.Id], lease.HolderIds);
    }

    [Fact]
    public void SignLease_TenantWithoutPhone_Throws()
    {
        var room = Fake.Area().AddRoom("Room 1");

        Expect.Rule<RoomException>(RoomException.HolderNeedsPhone,
            () => Fake.Owner().SignLease(room, [Fake.Tenant(withPhone: false)], Fake.Lease(Jan1)));
    }

    [Fact]
    public void SignLease_TenantWithEmailOnly_ThrowsUntilAPhoneIsAdded()
    {
        var room = Fake.Area().AddRoom("Room 1");
        var owner = Fake.Owner();
        var tenant = Fake.Tenant(withPhone: false);
        tenant.AddDocument(new ContactDetail(Guid.CreateVersion7(), null, "tenant@example.com"));

        Expect.Rule<RoomException>(RoomException.HolderNeedsPhone, () => owner.SignLease(room, [tenant], Fake.Lease(Jan1)));

        tenant.AddDocument(Fake.Contact());
        owner.SignLease(room, [tenant], Fake.Lease(Jan1));
        Assert.Equal(room.Id, tenant.Documents.OfType<Lease>().Single().RoomId);
    }

    [Fact]
    public void SignLease_LeaseAlreadyInForce_Throws()
    {
        var room = Fake.Area().AddRoom("Room 1");
        Fake.Sign(room, Jan1);

        Expect.Rule<RoomException>(RoomException.RoomAlreadyLet, () => Fake.Sign(room, Jan1));
    }

    [Fact]
    public void SignLease_SameLeaseForTwoRooms_Throws()
    {
        var area = Fake.Area();
        var lease = Fake.Sign(area.AddRoom("Room 1"), Jan1);

        Expect.Rule<RoomException>(RoomException.LeaseAlreadySigned,
            () => Fake.Owner().SignLease(area.AddRoom("Room 2"), [Fake.Tenant()], lease));
    }

    [Fact]
    public void Lease_ContractEndsBeforeStart_Throws()
    {
        Expect.Rule<RoomException>(RoomException.LeaseEndsBeforeStart, () => Fake.Lease(Dec31, contractEndOn: Jan1));
    }

    [Fact]
    public void Lease_NoMoveInDay_MovesInOnTheStartDay()
    {
        Assert.Equal(Jan1, Fake.Lease(Jan1).MovedInOn);
        Assert.Equal(new DateOnly(2026, 1, 4), Fake.Lease(Jan1, movedInOn: new DateOnly(2026, 1, 4)).MovedInOn);
    }

    [Fact]
    public void SignLease_AfterRenewal_OldEndedNewCurrent()
    {
        var room = Fake.Area().AddRoom("Room 1");
        var first = Fake.Sign(room, Jan1, Dec31);

        first.End(Dec31, "Renewed at a new price");
        var renewed = Fake.Sign(room, new DateOnly(2027, 1, 1), rent: 3_200_000m);

        Assert.Equal(Dec31, first.EndedOn);
        Assert.Equal("Renewed at a new price", first.EndReason);
        Assert.Same(renewed, room.CurrentLease);
        Assert.Equal(2, room.Leases.Count);
    }

    [Fact]
    public void SignLease_StartsBeforeLastLeaseEnded_Throws()
    {
        var room = Fake.Area().AddRoom("Room 1");
        Fake.Sign(room, Jan1).End(new DateOnly(2026, 6, 30), "The tenant moved out");

        Expect.Rule<RoomException>(RoomException.LeaseStartsBeforeLastEnded, () => Fake.Sign(room, new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public void SignLease_SameTenantForTwoRooms_Allowed()
    {
        var area = Fake.Area();
        var owner = Fake.Owner();
        var tenant = Fake.Tenant();

        owner.SignLease(area.AddRoom("Room 1"), [tenant], Fake.Lease(Jan1));
        owner.SignLease(area.AddRoom("Room 2"), [tenant], Fake.Lease(Jan1));

        Assert.Equal(2, tenant.Documents.OfType<Lease>().Count());
    }

    [Fact]
    public void End_Twice_Throws()
    {
        var lease = Fake.Sign(Fake.Area().AddRoom("Room 1"), Jan1);
        lease.End(Dec31, "The tenant moved out");

        Expect.Rule<RoomException>(RoomException.LeaseAlreadyEnded, () => lease.End(Dec31, "Ended by the owner"));
    }

    [Fact]
    public void End_WithoutReason_Throws()
    {
        var lease = Fake.Sign(Fake.Area().AddRoom("Room 1"), Jan1);

        Assert.Throws<ArgumentException>(() => lease.End(Dec31, " "));
        Assert.True(lease.IsActive);
    }
}
