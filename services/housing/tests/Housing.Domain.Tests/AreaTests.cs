namespace Housing.Domain.Tests;

// fake people, places and numbers only
public class AreaTests
{
    private static readonly DateOnly Jan1 = new(2026, 1, 1);
    private static readonly DateOnly Dec31 = new(2026, 12, 31);

    private static Area NewArea() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), "Test Area 1", "1 Test Street", 5, RentTiming.InAdvance, 5, FirstInvoice.IssueAtOnce);

    private static Tenant Holder(string name = "Tenant A") => new(Guid.CreateVersion7(), name, "0900000000");

    [Fact]
    public void AddRoom_NewName_AddsRoomWithVersion7Id()
    {
        var area = NewArea();

        var room = area.AddRoom("Room 1");

        Assert.Same(room, Assert.Single(area.Rooms));
        Assert.Equal(7, room.Id.Version);
    }

    [Fact]
    public void AddRoom_SameNameDifferentCase_Throws()
    {
        var area = NewArea();
        area.AddRoom("Room 1");

        Expect.Rule<AreaException>(HousingErrorCode.DuplicateRoomName, () => area.AddRoom(" room 1 "));
    }

    [Fact]
    public void FindRoom_IgnoresCaseAndSpaces()
    {
        var area = NewArea();
        var room = area.AddRoom("Room 1");

        Assert.Same(room, area.FindRoom("ROOM 1 "));
        Assert.Null(area.FindRoom("Room 2"));
    }

    [Fact]
    public void Owner_WithoutPhone_Throws()
    {
        Expect.Rule<PersonException>(HousingErrorCode.OwnerNeedsPhone, () => new Owner(Guid.CreateVersion7(), "Owner", " "));
    }

    [Fact]
    public void SignLease_EmptyRoom_LeaseIsCurrent()
    {
        var room = NewArea().AddRoom("Room 1");

        var lease = room.SignLease(Holder(), Jan1, Dec31, 3_000_000m, 3_000_000m);

        Assert.Same(lease, room.CurrentLease);
        Assert.True(lease.IsActive);
    }

    [Fact]
    public void SignLease_HolderWithoutPhone_Throws()
    {
        var room = NewArea().AddRoom("Room 1");
        var noPhone = new Tenant(Guid.CreateVersion7(), "Tenant B");

        Expect.Rule<LeaseException>(HousingErrorCode.HolderNeedsPhone, () => room.SignLease(noPhone, Jan1, Dec31, 3_000_000m, 3_000_000m));
    }

    [Fact]
    public void SignLease_LeaseAlreadyInForce_Throws()
    {
        var room = NewArea().AddRoom("Room 1");
        room.SignLease(Holder(), Jan1, Dec31, 3_000_000m, 3_000_000m);

        Expect.Rule<RoomException>(HousingErrorCode.RoomAlreadyLet,
            () => room.SignLease(Holder("Tenant B"), Jan1, Dec31, 3_000_000m, 3_000_000m));
    }

    [Fact]
    public void SignLease_ContractEndsBeforeStart_Throws()
    {
        var room = NewArea().AddRoom("Room 1");

        Expect.Rule<LeaseException>(HousingErrorCode.LeaseEndsBeforeStart, () => room.SignLease(Holder(), Dec31, Jan1, 3_000_000m, 3_000_000m));
    }

    [Fact]
    public void SignLease_AfterRenewal_OldEndedNewCurrent()
    {
        var room = NewArea().AddRoom("Room 1");
        var holder = Holder();
        var first = room.SignLease(holder, Jan1, Dec31, 3_000_000m, 3_000_000m);

        room.EndLease(Dec31);
        var renewed = room.SignLease(holder, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), 3_200_000m, 3_000_000m);

        Assert.Equal(Dec31, first.EndedOn);
        Assert.Same(renewed, room.CurrentLease);
        Assert.Equal(2, room.Leases.Count);
    }

    [Fact]
    public void SignLease_StartsBeforeLastLeaseEnded_Throws()
    {
        var room = NewArea().AddRoom("Room 1");
        room.SignLease(Holder(), Jan1, Dec31, 3_000_000m, 3_000_000m);
        room.EndLease(new DateOnly(2026, 6, 30));

        Expect.Rule<RoomException>(HousingErrorCode.LeaseStartsBeforeLastEnded,
            () => room.SignLease(Holder("Tenant B"), new DateOnly(2026, 6, 1), Dec31, 3_000_000m, 3_000_000m));
    }

    [Fact]
    public void SignLease_SameHolderForTwoRooms_Allowed()
    {
        var area = NewArea();
        var holder = Holder();

        area.AddRoom("Room 1").SignLease(holder, Jan1, Dec31, 3_000_000m, 3_000_000m);
        area.AddRoom("Room 2").SignLease(holder, Jan1, Dec31, 3_000_000m, 3_000_000m);

        Assert.All(area.Rooms, room => Assert.Same(holder, room.CurrentLease!.Holder));
    }

    [Fact]
    public void EndLease_NoLeaseInForce_Throws()
    {
        var room = NewArea().AddRoom("Room 1");

        Expect.Rule<RoomException>(HousingErrorCode.NoLeaseInForce, () => room.EndLease(Jan1));
    }

    [Fact]
    public void MoveIn_HolderNeedNotLiveThere_ResidentsAreSeparate()
    {
        var area = NewArea();
        var room = area.AddRoom("Room 1");
        room.SignLease(Holder("Manager"), Jan1, Dec31, 3_000_000m, 3_000_000m);
        var worker = new Tenant(Guid.CreateVersion7(), "Worker 1");

        room.MoveIn(worker);

        Assert.Same(worker, Assert.Single(room.Residents));
    }

    [Fact]
    public void MoveIn_PersonLivesInAnotherRoom_Throws()
    {
        var area = NewArea();
        var room1 = area.AddRoom("Room 1");
        var room2 = area.AddRoom("Room 2");
        var worker = new Tenant(Guid.CreateVersion7(), "Worker 1");
        room1.MoveIn(worker);

        Expect.Rule<RoomException>(HousingErrorCode.ResidentLivesElsewhere, () => room2.MoveIn(worker));
    }

    [Fact]
    public void MoveIn_AfterMovingOut_CanLiveInAnotherRoom()
    {
        var area = NewArea();
        var room1 = area.AddRoom("Room 1");
        var room2 = area.AddRoom("Room 2");
        var worker = new Tenant(Guid.CreateVersion7(), "Worker 1");
        room1.MoveIn(worker);

        room1.MoveOut(worker.Id);
        room2.MoveIn(worker);

        Assert.Empty(room1.Residents);
        Assert.Same(worker, Assert.Single(room2.Residents));
    }

    [Fact]
    public void MoveIn_SamePersonTwiceInOneRoom_Throws()
    {
        var room = NewArea().AddRoom("Room 1");
        var worker = new Tenant(Guid.CreateVersion7(), "Worker 1");
        room.MoveIn(worker);

        Expect.Rule<RoomException>(HousingErrorCode.ResidentLivesElsewhere, () => room.MoveIn(worker));
    }

    [Fact]
    public void MoveOut_NotLivingThere_Throws()
    {
        var room = NewArea().AddRoom("Room 1");

        Expect.Rule<RoomException>(HousingErrorCode.ResidentNotFound, () => room.MoveOut(Guid.CreateVersion7()));
    }

    [Fact]
    public void Register_ValidDates_ReplacesEarlierRegistration()
    {
        var tenant = Holder();
        tenant.Register(Jan1, new DateOnly(2026, 6, 30), [Guid.CreateVersion7()]);

        tenant.Register(new DateOnly(2026, 7, 1), Dec31, [Guid.CreateVersion7(), Guid.CreateVersion7()]);

        Assert.Equal(Dec31, tenant.Registration!.ExpiresOn);
        Assert.Equal(2, tenant.Registration.DocumentIds.Count);
    }

    [Fact]
    public void Register_ExpiresBeforeRegistered_Throws()
    {
        Expect.Rule<PersonException>(HousingErrorCode.RegistrationExpiresBeforeStart, () => Holder().Register(Dec31, Jan1, []));
    }
}
